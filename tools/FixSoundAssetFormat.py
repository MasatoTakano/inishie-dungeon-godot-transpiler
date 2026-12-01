# FFDec が 8bit DefineSound を「16bit宣言 + 8bitデータ」の破損WAVとして書き出した問題の修正。
# inishie.swf から該当音（SymbolClass: SndN -> ID -> DefineSound が 8bit raw）を抽出し、
# 8bit unsigned -> 16bit signed へ正しくスケール変換した WAV を audio/se/SndN.wav へ上書きする。
# 元アセット (ffdec_export/) は変更しない。
#
# 実行: py tools/FixSoundAssetFormat.py [--dry-run]
import struct
import sys
import zlib


def parse_tags(data):
    pos = 0
    n = len(data)
    while pos + 2 <= n:
        code_and_length, = struct.unpack_from('<H', data, pos)
        pos += 2
        tag_code = code_and_length >> 6
        length = code_and_length & 0x3F
        if length == 0x3F:
            length, = struct.unpack_from('<I', data, pos)
            pos += 4
        if pos + length > n:
            break
        yield tag_code, data[pos:pos + length]
        pos += length


def read_swf_body(path):
    raw = open(path, 'rb').read()
    if raw[:3] == b'CWS':
        return zlib.decompress(raw[8:])
    return raw[8:]


SOUND_RATE = {0: 5512, 1: 11025, 2: 22050, 3: 44100}


def load_swf_tables():
    body = read_swf_body('inishie.swf')
    nbits = body[0] >> 3
    pos = ((5 + nbits * 4) + 7) // 8 + 4
    tags = list(parse_tags(body[pos:]))

    name_to_cid = {}
    for code, data in tags:
        if code == 76:
            num, = struct.unpack_from('<H', data, 0)
            off = 2
            for _ in range(num):
                if off + 2 > len(data):
                    break
                cid, = struct.unpack_from('<H', data, off)
                off += 2
                end = data.index(b'\x00', off)
                name_to_cid[data[off:end].decode('utf-8', 'replace')] = cid
                off = end + 1

    defs = {}
    for code, data in tags:
        if code == 14:
            cid, = struct.unpack_from('<H', data, 0)
            flags = data[2]
            defs[cid] = {
                'fmt': flags >> 4,
                'rate': SOUND_RATE[(flags >> 2) & 3],
                'bits': 8 + ((flags >> 1) & 1) * 8,
                'ch': (flags & 1) + 1,
                'samples': struct.unpack_from('<I', data, 3)[0],
                'data': data[7:],
            }
    return name_to_cid, defs


def read_wav_fmt(path):
    b = open(path, 'rb').read()
    if b[:4] != b'RIFF':
        return None
    pos = 12
    fmt = data_len = None
    while pos + 8 <= len(b):
        cid = b[pos:pos + 4]
        sz, = struct.unpack_from('<I', b, pos + 4)
        chunk = b[pos + 8:pos + 8 + sz]
        if cid == b'fmt ':
            fmt = struct.unpack_from('<HHIIHH', chunk, 0)
        elif cid == b'data':
            data_len = sz
        pos += 8 + sz + (sz & 1)
    return fmt, data_len


def write_wav_16bit(path, rate, samples_u8):
    # 8bit unsigned (128中心) を 16bit signed へスケール。
    pcm = bytearray(len(samples_u8) * 2)
    for i, b in enumerate(samples_u8):
        struct.pack_into('<h', pcm, i * 2, (b - 128) << 8)
    data = bytes(pcm)
    header = b'RIFF' + struct.pack('<I', 36 + len(data)) + b'WAVE'
    header += b'fmt ' + struct.pack('<IHHIIHH', 16, 1, 1, rate, rate * 2, 2, 16)
    header += b'data' + struct.pack('<I', len(data))
    with open(path, 'wb') as f:
        f.write(header + data)


def main():
    dry_run = '--dry-run' in sys.argv
    name_to_cid, defs = load_swf_tables()

    import glob
    import os
    import re
    fixed, skipped = [], []
    for path in sorted(glob.glob('audio/se/Snd*.wav')):
        m = re.match(r'Snd(\d+)\.wav$', os.path.basename(path))
        if not m:
            continue
        name = f'Snd{int(m.group(1))}'
        cid = name_to_cid.get(name)
        if cid is None or cid not in defs:
            continue
        d = defs[cid]
        wav = read_wav_fmt(path)
        if wav is None:
            continue
        fmt, data_len = wav
        # 対象: SWF定義が8bit raw かつ WAVが16bit宣言（FFDecの破損出力）
        if d['fmt'] != 0 or d['bits'] != 8 or fmt[5] != 16 or d['ch'] != 1:
            continue
        if data_len != len(d['data']):
            skipped.append((path, 'データ長がSWF定義と不一致'))
            continue
        fixed.append((path, d['rate'], d['samples']))
        if not dry_run:
            write_wav_16bit(path, d['rate'], d['data'])

    print(f'修正: {len(fixed)} 件' + ('（dry-run）' if dry_run else ''))
    for path, rate, samples in fixed:
        dur = round(samples / rate * 1000, 1)
        print(f'  {path}: {rate}Hz mono 16bit, {samples}samples ({dur}ms)')
    for row in skipped:
        print(f'  スキップ: {row}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
