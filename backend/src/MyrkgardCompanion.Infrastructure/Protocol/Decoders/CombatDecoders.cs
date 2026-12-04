using System.Buffers.Binary;
using System.Collections.Concurrent;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Infrastructure.Protocol.Decoders;

/// <summary>Decodificador do registro 0x0438 (dano direto e cura direta no AION 2).</summary>
public sealed class DamageRecordDecoder : IPacketRecordDecoder
{
    private const int MaxPlausibleDamage = 10_000_000;
    private readonly ISkillRepository _skills;
    private readonly ICombatDataStore _store;
    private readonly ConcurrentDictionary<(int Actor, int Target, int RawSkill, byte Counter, long Damage), long> _dedup = new();

    public DamageRecordDecoder(ISkillRepository skills, ICombatDataStore store)
    {
        _skills = skills;
        _store = store;
    }

    public ushort Opcode => 0x0438;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var targetId)) return;
        if (!VarintReader.TryReadInt32(body, ref pos, out var switchVar)) return;

        var sub = switchVar & 0x0F;
        if (sub < 4) return; // eventos de esquiva/resistência sem dano

        if (!VarintReader.TryReadInt32(body, ref pos, out _)) return; // flag
        if (!VarintReader.TryReadInt32(body, ref pos, out var actorId)) return;
        if (actorId < 100 && !_store.IsConfirmedPlayer(actorId)) return;

        if (pos + 5 > body.Length) return;
        var rawSkill = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(pos, 4));
        var eventCounter = body[pos + 4];
        pos += 5;

        var skillCode = NormalizeSkillCode(rawSkill);

        if (!VarintReader.TryReadInt32(body, ref pos, out var hitType)) return;
        if (hitType is 36 or 37 or 39 or 40 or 41 or 42) return; // sem dano

        var flagsKind = sub & 3;
        int flagsLen;
        if (flagsKind == 2)
        {
            var scalePos = pos + 1;
            if (scalePos >= body.Length || !VarintReader.TryReadUInt32(body, ref scalePos, out _)) return;
            var scaleLen = scalePos - (pos + 1);
            flagsLen = 10 + scaleLen;
        }
        else if (flagsKind == 0)
        {
            flagsLen = 8;
        }
        else
        {
            flagsLen = flagsKind == 1 ? 13 : 15;
        }

        if (pos + flagsLen > body.Length) return;
        var flagsSpan = body.Slice(pos, flagsLen);
        var flags = DecodeFlags(flagsSpan, hitType);
        pos += flagsLen;

        if (!VarintReader.TryReadInt32(body, ref pos, out _)) return; // unknown
        if (!VarintReader.TryReadInt32(body, ref pos, out var damage)) return;
        if (hitType < 0 || hitType > 72 || damage <= 0 || damage > MaxPlausibleDamage) return;

        var loop = 0;
        if (pos < body.Length)
        {
            var nextPos = pos;
            if (VarintReader.TryReadInt32(body, ref nextPos, out var lv))
            {
                loop = lv;
                pos = nextPos;
            }
        }

        // Filtro contra registros fantasma (loop=0 + trailer fora do padrão)
        if (flagsLen >= 4 && loop == 0)
        {
            var trail = BinaryPrimitives.ReadUInt32LittleEndian(flagsSpan[^4..]);
            if (trail > 16) return;
        }

        var multiCount = 0;
        long multiDamage = 0;
        if (pos < body.Length)
        {
            var mhPos = pos;
            if (VarintReader.TryReadInt32(body, ref mhPos, out var mhN) && mhN is >= 1 and <= 10)
            {
                pos = mhPos;
                for (var i = 0; i < mhN && pos < body.Length; i++)
                {
                    if (!VarintReader.TryReadInt32(body, ref pos, out var mhDmg)) break;
                    if (mhDmg is > 0 and < MaxPlausibleDamage)
                    {
                        multiCount++;
                        multiDamage += mhDmg;
                    }
                }
            }
        }

        var isHeal = _skills.IsDirectHealSkill(skillCode) || _skills.IsDirectHealSkill(rawSkill);
        if (actorId == targetId && !isHeal) return;

        if (IsDuplicate(actorId, targetId, rawSkill, eventCounter, damage, timestampMs)) return;

        if (isHeal) flags |= DamageFlags.Heal;
        if (multiCount > 0) flags |= DamageFlags.MultiHit;

        sink.EmitDamage(new DamageEvent
        {
            Timestamp = timestampMs,
            ActorId = actorId,
            TargetId = targetId,
            Damage = damage,
            SkillCode = skillCode,
            Flags = flags,
            IsDoT = false,
            IsHeal = isHeal,
            MultiHitCount = multiCount,
            MultiHitDamage = multiDamage,
        });
    }

    private static int NormalizeSkillCode(int raw) =>
        raw >= 10_000 ? (raw / 10_000) * 10_000 : raw;

    private static DamageFlags DecodeFlags(ReadOnlySpan<byte> flagsBlock, int hitType)
    {
        var f = hitType == 3 ? DamageFlags.Critical : DamageFlags.None;
        if (flagsBlock.Length < 10) return f;

        var b = flagsBlock[0];
        if ((b & 0x01) != 0) f |= DamageFlags.BackAttack;
        if ((b & 0x02) != 0) f |= DamageFlags.Parry;
        if ((b & 0x04) != 0) f |= DamageFlags.Block;
        if ((b & 0x08) != 0) f |= DamageFlags.Perfect;
        if ((b & 0x10) != 0) f |= DamageFlags.Double;
        return f;
    }

    private bool IsDuplicate(int actor, int target, int rawSkill, byte counter, long damage, long nowMs)
    {
        var key = (actor, target, rawSkill, counter, damage);
        if (_dedup.TryGetValue(key, out var prev) && nowMs - prev < 400)
            return true;

        _dedup[key] = nowMs;
        if (_dedup.Count > 4096)
        {
            foreach (var kv in _dedup)
                if (nowMs - kv.Value > 2000) _dedup.TryRemove(kv.Key, out _);
        }
        return false;
    }
}

/// <summary>Decodificador do registro 0x0538 (dano contínuo / DoT no AION 2).</summary>
public sealed class DotRecordDecoder : IPacketRecordDecoder
{
    private const int MaxPlausibleDamage = 10_000_000;
    private readonly ISkillRepository _skills;
    private readonly ICombatDataStore _store;

    public DotRecordDecoder(ISkillRepository skills, ICombatDataStore store)
    {
        _skills = skills;
        _store = store;
    }

    public ushort Opcode => 0x0538;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var targetId)) return;
        if (pos >= body.Length) return;
        pos++; // mode byte
        if (!VarintReader.TryReadInt32(body, ref pos, out var actorId)) return;
        if (actorId < 100 && !_store.IsConfirmedPlayer(actorId)) return;
        if (!VarintReader.TryReadInt32(body, ref pos, out _)) return; // tick key
        if (pos + 4 > body.Length) return;

        var skillCode = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(pos, 4)) / 100;
        pos += 4;
        if (skillCode <= 0) return;

        if (!VarintReader.TryReadInt32(body, ref pos, out var damage)) return;
        if (damage <= 0 || damage > MaxPlausibleDamage) return;

        var isHeal = _skills.IsDirectHealSkill(skillCode);
        if (actorId == targetId && !isHeal) return;

        sink.EmitDamage(new DamageEvent
        {
            Timestamp = timestampMs,
            ActorId = actorId,
            TargetId = targetId,
            Damage = damage,
            SkillCode = skillCode,
            Flags = isHeal ? DamageFlags.Heal | DamageFlags.DoT : DamageFlags.DoT,
            IsDoT = true,
            IsHeal = isHeal,
        });
    }
}

/// <summary>Decodificador do registro 0x0938 (conjuração de skill / mecânica de chefe).</summary>
public sealed class SkillCastRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x0938;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var casterId) || casterId <= 0) return;
        pos++; // byte de controle
        if (pos + 4 > body.Length) return;

        var skillCode = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(pos, 4));
        if (skillCode <= 0 || skillCode >= 10_000_000) return;

        sink.EmitBossSkillCast(new BossSkillCastEvent(casterId, skillCode, timestampMs));
    }
}

/// <summary>Decodificador do container em lote 0x3D38 (extrai sub-registros e reencaminha ao parser).</summary>
public sealed class BatchContainerDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x3D38;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        var count = 0;
        while (pos + 3 <= body.Length && count < 32)
        {
            var next = pos;
            if (!VarintReader.TryReadUInt32(body, ref next, out var len) || len < 6) break;
            var actualLen = (int)len - 3;
            var end = Math.Min(body.Length, pos + actualLen);
            if (end < next + 2) break;

            sink.DispatchEmbeddedRecord(body[pos..end], timestampMs);
            count++;
            pos += actualLen;
        }
    }
}
