#!/usr/bin/env python3
"""
inno67_extract.py — extrator mínimo para instaladores Inno Setup 6.5–6.7 (não criptografados).

Escrito porque o innoextract 1.9 / master (fev/2025) só suporta até Inno 6.4.
Formato documentado em .claude/achados/01-formato-instalador-inno67.md

Uso:
    python3 -I inno67_extract.py <setup.exe> <diretorio_saida> [--list]
"""
import hashlib
import lzma
import os
import struct
import sys
import zlib

LOADER_MAGIC = b"rDlPtS\xcd\xe6\xd7\x7b\x0b\x2a"
SETUP_ID_PREFIX = b"Inno Setup Setup Data ("
CHUNK_MAGIC = b"zlb\x1a"
LOC_ENTRY_SIZE = 89  # TSetupFileLocationEntry packed (6.7.0)

FLO_VERSION_INFO_VALID = 1 << 0
FLO_TIMESTAMP_UTC = 1 << 1
FLO_CALL_INSTR_OPT = 1 << 2
FLO_CHUNK_ENCRYPTED = 1 << 3
FLO_CHUNK_COMPRESSED = 1 << 4


class InnoError(Exception):
    pass


def crc32(b):
    return zlib.crc32(b) & 0xFFFFFFFF


# --------------------------------------------------------------------------- loader
def read_loader_table(d):
    t = d.find(LOADER_MAGIC)
    if t < 0:
        raise InnoError("offset table (rDlPtS) não encontrada")
    ver = struct.unpack_from("<I", d, t + 12)[0]
    if ver != 2:
        raise InnoError(f"versão da offset table não suportada: {ver}")
    # v2 (Inno 6.5+): offsets em Int64; CRC cobre os 0x3C bytes iniciais
    if crc32(d[t:t + 0x3C]) != struct.unpack_from("<I", d, t + 0x3C)[0]:
        raise InnoError("CRC da offset table inválido")
    total, off_exe = struct.unpack_from("<qq", d, t + 16)
    size_exe, crc_exe = struct.unpack_from("<II", d, t + 32)
    off0, off1 = struct.unpack_from("<qq", d, t + 40)
    return dict(table=t, total=total, off_exe=off_exe, size_exe=size_exe,
                crc_exe=crc_exe, off0=off0, off1=off1)


# ------------------------------------------------------------ compressed blocks
def lzma1_raw(buf):
    props, dsz = buf[0], struct.unpack_from("<I", buf, 1)[0]
    lc, rest = props % 9, props // 9
    f = {"id": lzma.FILTER_LZMA1, "dict_size": dsz, "lc": lc, "lp": rest % 5, "pb": rest // 5}
    return lzma.LZMADecompressor(lzma.FORMAT_RAW, filters=[f]).decompress(buf[5:])


def read_block(d, b):
    """TCompressedBlockReader (6.5+): CRC32 | StoredSize:Int64 | Compressed:Byte | (CRC32 + <=4096 bytes)*"""
    if crc32(d[b + 4:b + 13]) != struct.unpack_from("<I", d, b)[0]:
        raise InnoError(f"CRC do cabeçalho de bloco inválido em {b:#x}")
    size = struct.unpack_from("<q", d, b + 4)[0]
    compressed = d[b + 12]
    p, rem, out = b + 13, size, bytearray()
    while rem > 0:
        c = struct.unpack_from("<I", d, p)[0]
        n = min(4096, rem - 4)
        ch = d[p + 4:p + 4 + n]
        if crc32(ch) != c:
            raise InnoError(f"CRC de sub-bloco inválido em {p:#x}")
        out += ch
        p += 4 + n
        rem -= 4 + n
    return (lzma1_raw(bytes(out)) if compressed else bytes(out)), p


# ------------------------------------------------------------- Delphi readers
class Reader:
    def __init__(self, b, p=0):
        self.b, self.p = b, p

    def i32(self):
        v = struct.unpack_from("<i", self.b, self.p)[0]
        self.p += 4
        return v

    def raw(self, n):
        v = self.b[self.p:self.p + n]
        self.p += n
        return v

    def string(self):  # Delphi String (UTF-16LE), prefixo = nº de bytes
        n = self.i32()
        if n < 0 or n > 1 << 20:
            raise InnoError("string inválida")
        return self.raw(n).decode("utf-16le")

    def ansistring(self):
        n = self.i32()
        if n < 0 or n > 1 << 24:
            raise InnoError("ansistring inválida")
        return self.raw(n)


FILE_STRINGS = ["SourceFilename", "DestName", "InstallFontName", "StrongAssemblyName",
                "Components", "Tasks", "Languages", "Check", "AfterInstall", "BeforeInstall",
                "Excludes", "DownloadISSigSource", "DownloadUserName", "DownloadPassword",
                "ExtractArchivePassword"]


def parse_file_entry(h, p):
    r = Reader(h, p)
    e = {k: r.string() for k in FILE_STRINGS}
    e["ISSigAllowedKeys"] = r.ansistring()
    e["Hash"] = r.raw(32)
    e["VerifyType"] = r.raw(1)[0]
    r.raw(20)  # MinVersion, OnlyBelowVersion
    e["LocationEntry"] = r.i32()
    e["Attribs"] = r.i32()
    e["ExternalSize"] = struct.unpack("<q", r.raw(8))[0]
    r.raw(2)  # PermissionsEntry
    e["Options"] = int.from_bytes(r.raw(8), "little")
    e["FileType"] = r.raw(1)[0]
    return e, r.p


def find_file_entries(h, nloc):
    """Localiza TSetupFileEntry por varredura: SourceFilename vazio seguido de DestName '{...'"""
    entries, seen = [], set()
    needle = "{".encode("utf-16le")
    i = 0
    while True:
        i = h.find(needle, i)
        if i < 0:
            break
        start = i - 8
        i += 2
        if start < 0 or struct.unpack_from("<i", h, start)[0] != 0:
            continue
        n = struct.unpack_from("<i", h, start + 4)[0]
        if n <= 0 or n % 2 or n > 4096:
            continue
        try:
            e, end = parse_file_entry(h, start)
        except (InnoError, UnicodeDecodeError, struct.error):
            continue
        if not (0 <= e["LocationEntry"] < nloc) or e["FileType"] > 1 or e["VerifyType"] > 2:
            continue
        if e["LocationEntry"] in seen:
            continue
        seen.add(e["LocationEntry"])
        e["_offset"] = start
        entries.append(e)
        i = end
    return entries


def parse_locations(b2):
    locs = []
    for k in range(len(b2) // LOC_ENTRY_SIZE):
        o = k * LOC_ENTRY_SIZE
        fs, ls, start, sub, orig, csize = struct.unpack_from("<iiqqqq", b2, o)
        sha = b2[o + 40:o + 72]
        ts = struct.unpack_from("<Q", b2, o + 72)[0]
        vms, vls = struct.unpack_from("<II", b2, o + 80)
        flags = b2[o + 88]
        locs.append(dict(first_slice=fs, last_slice=ls, start=start, sub=sub, size=orig,
                         csize=csize, sha256=sha, filetime=ts, ver=(vms, vls), flags=flags))
    return locs


# ------------------------------------------------------------------- filters
def call_instr_decode(buf, flip_high_byte=True, block_size=0x10000):
    """Inverso do 'call instruction optimization' do Inno 5.3.9+ (port do innoextract)."""
    b = bytearray(buf)
    n = len(b)
    i = 0
    while i < n:
        p8 = b.find(b"\xe8", i)
        p9 = b.find(b"\xe9", i)
        cands = [x for x in (p8, p9) if x >= 0]
        if not cands:
            break
        p = min(cands)
        if block_size - (p % block_size) < 5:
            i = p + 1
            continue
        if p + 5 > n:
            break
        if b[p + 4] in (0x00, 0xFF):
            addr = (p + 5) & 0xFFFFFF
            rel = ((b[p + 1] | (b[p + 2] << 8) | (b[p + 3] << 16)) - addr) & 0xFFFFFFFF
            b[p + 1] = rel & 0xFF
            b[p + 2] = (rel >> 8) & 0xFF
            b[p + 3] = (rel >> 16) & 0xFF
            if flip_high_byte and rel & 0x800000:
                b[p + 4] = (~b[p + 4]) & 0xFF
        i = p + 5
    return bytes(b)


def decompress_chunk(d, data_base, loc, method):
    p = data_base + loc["start"]
    if d[p:p + 4] != CHUNK_MAGIC:
        raise InnoError(f"magic de chunk ausente em {p:#x}")
    raw = d[p + 4:p + 4 + loc["csize"]]
    if loc["flags"] & FLO_CHUNK_ENCRYPTED:
        raise InnoError("chunk criptografado (não suportado)")
    if not loc["flags"] & FLO_CHUNK_COMPRESSED:
        return raw
    if method == "lzma2":
        prop = raw[0]
        dsz = 0xFFFFFFFF if prop == 40 else (2 | (prop & 1)) << (prop // 2 + 11)
        dec = lzma.LZMADecompressor(lzma.FORMAT_RAW, filters=[{"id": lzma.FILTER_LZMA2, "dict_size": dsz}])
        return dec.decompress(raw[1:])
    return lzma1_raw(raw)


def detect_method(d, data_base, loc):
    p = data_base + loc["start"] + 4
    # LZMA2: byte de dicionário (<=40) seguido de controle 0xE0/0x01; LZMA1: props (0x5D típico)
    return "lzma2" if d[p] <= 40 and d[p + 1] in (0xE0, 0xE1, 0xE2, 0x01) else "lzma1"


# ---------------------------------------------------------------------- main
def safe_path(dest):
    rel = dest.replace("\\", "/")
    for const in ("app", "tmp", "sys", "win", "userappdata", "localappdata", "commonappdata"):
        rel = rel.replace("{" + const + "}", const)
    parts = [x for x in rel.split("/") if x not in ("", ".", "..")]
    return os.path.join(*parts)


def main(argv):
    if len(argv) < 3:
        print(__doc__)
        return 2
    exe, outdir, only_list = argv[1], argv[2], "--list" in argv
    d = open(exe, "rb").read()
    lt = read_loader_table(d)
    sid = d[lt["off0"]:lt["off0"] + 64]
    if not sid.startswith(SETUP_ID_PREFIX):
        raise InnoError("SetupID não encontrado em Offset0")
    print("SetupID:", sid.rstrip(b"\0").decode())
    eh = lt["off0"] + 64
    if crc32(d[eh + 4:eh + 4 + 49]) != struct.unpack_from("<I", d, eh)[0]:
        raise InnoError("CRC do TSetupEncryptionHeader inválido")
    if d[eh + 4] != 0:
        raise InnoError(f"instalador criptografado (EncryptionUse={d[eh + 4]})")
    h1, nxt = read_block(d, eh + 4 + 49)
    b2, _ = read_block(d, nxt)
    locs = parse_locations(b2)
    files = find_file_entries(h1, len(locs))
    print(f"location entries: {len(locs)}  file entries: {len(files)}")

    os.makedirs(outdir, exist_ok=True)
    with open(os.path.join(outdir, "_setup0_header.bin"), "wb") as f:
        f.write(h1)
    by_loc = {}
    for e in files:
        by_loc.setdefault(e["LocationEntry"], []).append(e)

    manifest, ok, bad = [], 0, 0
    order = sorted(range(len(locs)), key=lambda k: (locs[k]["start"], locs[k]["sub"]))
    cache_key, cache = None, None
    method = None
    for k in order:
        loc = locs[k]
        for e in by_loc.get(k, []):
            manifest.append(f'{loc["size"]:>12}  {loc["sha256"].hex()}  {e["DestName"]}')
        if only_list or k not in by_loc:
            continue
        if method is None:
            method = detect_method(d, lt["off1"], loc)
            print("compressão de chunks:", method)
        if cache_key != loc["start"]:
            cache = decompress_chunk(d, lt["off1"], loc, method)
            cache_key = loc["start"]
        data = cache[loc["sub"]:loc["sub"] + loc["size"]]
        if loc["flags"] & FLO_CALL_INSTR_OPT:
            data = call_instr_decode(data)
        good = hashlib.sha256(data).digest() == loc["sha256"]
        ok += good
        bad += not good
        for e in by_loc[k]:
            path = os.path.join(outdir, safe_path(e["DestName"]))
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "wb") as f:
                f.write(data)
            if not good:
                print("SHA256 DIVERGENTE:", e["DestName"])
    with open(os.path.join(outdir, "_manifest.txt"), "w") as f:
        f.write("\n".join(manifest) + "\n")
    missing = [k for k in range(len(locs)) if k not in by_loc]
    print(f"OK: {ok}  falhas de hash: {bad}  locations sem file entry: {len(missing)}")
    return 0 if bad == 0 else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
