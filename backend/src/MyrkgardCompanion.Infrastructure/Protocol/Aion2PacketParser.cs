using System.Buffers.Binary;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Infrastructure.Protocol;

/// <summary>
/// Contexto de emissão passado aos decodificadores de pacotes do protocolo AION 2.
/// </summary>
public interface IPacketEventSink
{
    void EmitDamage(DamageEvent e);
    void EmitNickname(NicknameDiscoveredEvent e);
    void EmitLocalPlayer(LocalPlayerDiscoveredEvent e);
    void EmitMobName(MobNameDiscoveredEvent e);
    void EmitNpcTemplate(NpcTemplateDiscoveredEvent e);
    void EmitSummonDetected(SummonDetectedEvent e);
    void EmitSummonAppeared(SummonAppearedEvent e);
    void EmitNpcAppeared(NpcAppearedEvent e);
    void EmitEntityRemoved(EntityRemovedEvent e);
    void EmitHpUpdate(HpUpdateEvent e);
    void EmitBossSkillCast(BossSkillCastEvent e);
    void EmitBossEnrage(BossEnrageEvent e);
    void EmitServerClock(ServerClockEvent e);
    void EmitPetCollection(PetCollectionEvent e);
    void EmitPetSoulsGained(PetSoulsGainedEvent e);
    void EmitPetLeveledUp(PetLeveledUpEvent e);
}

/// <summary>Contrato extensível para decodificadores de opcodes individuais do protocolo AION 2.</summary>
public interface IPacketRecordDecoder
{
    ushort Opcode { get; }
    void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink);
}

/// <summary>
/// Parser próprio (clean-room) do fluxo TCP servidor→cliente do AION 2 (porta padrão 13328).
/// Isola streams por tupla (srcPort, dstPort, device), remonta quadros varint/LZ4 e despacha opcodes
/// para decodificadores registrados.
/// </summary>
public sealed class Aion2PacketParser : IPacketParser, IPacketEventSink
{
    public const ushort DefaultGamePort = 13328;

    private readonly ILogger<Aion2PacketParser> _logger;
    private readonly ConcurrentDictionary<(ushort Src, ushort Dst, string Device), GameStreamReassembler> _streams = new();
    private readonly Dictionary<ushort, IPacketRecordDecoder> _decoders = new();
    private string? _lockedDevice;
    private long _framesDecoded;
    private long _unknownOpcodes;

    public Aion2PacketParser(ILogger<Aion2PacketParser> logger, IEnumerable<IPacketRecordDecoder>? decoders = null)
    {
        _logger = logger;
        if (decoders is not null)
        {
            foreach (var decoder in decoders)
                _decoders[decoder.Opcode] = decoder;
        }
    }

    public long FramesDecoded => Interlocked.Read(ref _framesDecoded);
    public long UnknownOpcodes => Interlocked.Read(ref _unknownOpcodes);
    public string? LockedDevice => _lockedDevice;

    public event EventHandler<DamageEvent>? DamageEventParsed;
    public event EventHandler<NicknameDiscoveredEvent>? NicknameDiscovered;
    public event EventHandler<LocalPlayerDiscoveredEvent>? LocalPlayerDiscovered;
    public event EventHandler<MobNameDiscoveredEvent>? MobNameDiscovered;
    public event EventHandler<NpcTemplateDiscoveredEvent>? NpcTemplateDiscovered;
    public event EventHandler<SummonDetectedEvent>? SummonDetected;
    public event EventHandler<SummonAppearedEvent>? SummonAppeared;
    public event EventHandler<NpcAppearedEvent>? NpcAppeared;
    public event EventHandler<EntityRemovedEvent>? EntityRemoved;
    public event EventHandler<HpUpdateEvent>? HpUpdateEventParsed;
    public event EventHandler<BossSkillCastEvent>? BossSkillCastEventParsed;
    public event EventHandler<BossEnrageEvent>? BossEnrageDetected;
    public event EventHandler<ServerClockEvent>? ServerClockDiscovered;
    public event EventHandler<PetCollectionEvent>? PetCollectionReceived;
    public event EventHandler<PetSoulsGainedEvent>? PetSoulsGained;
    public event EventHandler<PetLeveledUpEvent>? PetLeveledUp;

    public void RegisterDecoder(IPacketRecordDecoder decoder) => _decoders[decoder.Opcode] = decoder;

    public void ProcessPayload(CapturedPayload payload)
    {
        if (payload.Payload.Length == 0) return;

        // Filtra tráfego que não pertence à porta do servidor de jogo (ou túnel loopback).
        if (payload.SourcePort != DefaultGamePort && payload.DestinationPort != DefaultGamePort)
            return;

        if (_lockedDevice is null)
        {
            _lockedDevice = payload.DeviceName;
            _logger.LogInformation("Stream AION 2 detectado em {Device} ({Src}->{Dst})",
                payload.DeviceName, payload.SourcePort, payload.DestinationPort);
        }

        var key = (payload.SourcePort, payload.DestinationPort, payload.DeviceName);
        var stream = _streams.GetOrAdd(key, _ => new GameStreamReassembler());
        stream.Append(payload.Payload);

        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var frame in stream.DrainFrames())
        {
            Interlocked.Increment(ref _framesDecoded);
            DispatchFrame(frame, nowMs);
        }
    }

    public void ResetEntityLife(int entityId)
    {
        // Ponto de extensão para limpar caches por entidade quando um NPC/invocação despawna.
    }

    private void DispatchFrame(ReadOnlySpan<byte> frame, long timestampMs)
    {
        if (frame.Length < 2) return;

        // Se o quadro iniciar com marcador comprimido (0xFF + uint32 tamanho descomprimido LE + bloco LZ4)
        if (frame[0] == 0xFF && frame.Length > 5)
        {
            var uncompressedLen = BinaryPrimitives.ReadInt32LittleEndian(frame.Slice(1, 4));
            if (GameStreamReassembler.TryDecompressLz4(frame[5..], uncompressedLen, out var plain))
            {
                DispatchSubRecords(plain, timestampMs);
                return;
            }
        }

        DispatchSingleRecord(frame, timestampMs);
    }

    private void DispatchSubRecords(ReadOnlySpan<byte> bundle, long timestampMs)
    {
        // Só trata como lote multi-registro se os prefixos varint particionarem exatamente o buffer inteiro
        // com cada registro tendo ao menos 2 bytes (opcode). Caso contrário, despacha como registro único.
        if (TrySplitVarintRecords(bundle, out var slices))
        {
            foreach (var (start, len) in slices)
                DispatchSingleRecord(bundle.Slice(start, len), timestampMs);
            return;
        }

        DispatchSingleRecord(bundle, timestampMs);
    }

    private static bool TrySplitVarintRecords(ReadOnlySpan<byte> bundle, out List<(int Start, int Length)> slices)
    {
        slices = new List<(int, int)>();
        var offset = 0;
        while (offset < bundle.Length)
        {
            if (!VarintReader.TryReadUInt32(bundle, ref offset, out var len) || len < 2 || offset + (int)len > bundle.Length)
                return false;
            slices.Add((offset, (int)len));
            offset += (int)len;
        }
        return slices.Count > 0 && offset == bundle.Length;
    }

    private void DispatchSingleRecord(ReadOnlySpan<byte> record, long timestampMs)
    {
        if (record.Length < 2) return;
        var opcode = BinaryPrimitives.ReadUInt16BigEndian(record[..2]);
        var body = record[2..];

        if (_decoders.TryGetValue(opcode, out var decoder))
        {
            try { decoder.Decode(body, timestampMs, this); }
            catch (Exception ex) { _logger.LogTrace(ex, "Erro decodificando opcode 0x{Op:X4}", opcode); }
        }
        else
        {
            Interlocked.Increment(ref _unknownOpcodes);
            if (_logger.IsEnabled(LogLevel.Trace))
                _logger.LogTrace("Opcode não mapeado 0x{Op:X4} ({Len} bytes)", opcode, body.Length);
        }
    }

    public void EmitDamage(DamageEvent e) => DamageEventParsed?.Invoke(this, e);
    public void EmitNickname(NicknameDiscoveredEvent e) => NicknameDiscovered?.Invoke(this, e);
    public void EmitLocalPlayer(LocalPlayerDiscoveredEvent e) => LocalPlayerDiscovered?.Invoke(this, e);
    public void EmitMobName(MobNameDiscoveredEvent e) => MobNameDiscovered?.Invoke(this, e);
    public void EmitNpcTemplate(NpcTemplateDiscoveredEvent e) => NpcTemplateDiscovered?.Invoke(this, e);
    public void EmitSummonDetected(SummonDetectedEvent e) => SummonDetected?.Invoke(this, e);
    public void EmitSummonAppeared(SummonAppearedEvent e) => SummonAppeared?.Invoke(this, e);
    public void EmitNpcAppeared(NpcAppearedEvent e) => NpcAppeared?.Invoke(this, e);
    public void EmitEntityRemoved(EntityRemovedEvent e) => EntityRemoved?.Invoke(this, e);
    public void EmitHpUpdate(HpUpdateEvent e) => HpUpdateEventParsed?.Invoke(this, e);
    public void EmitBossSkillCast(BossSkillCastEvent e) => BossSkillCastEventParsed?.Invoke(this, e);
    public void EmitBossEnrage(BossEnrageEvent e) => BossEnrageDetected?.Invoke(this, e);
    public void EmitServerClock(ServerClockEvent e) => ServerClockDiscovered?.Invoke(this, e);
    public void EmitPetCollection(PetCollectionEvent e) => PetCollectionReceived?.Invoke(this, e);
    public void EmitPetSoulsGained(PetSoulsGainedEvent e) => PetSoulsGained?.Invoke(this, e);
    public void EmitPetLeveledUp(PetLeveledUpEvent e) => PetLeveledUp?.Invoke(this, e);
}
