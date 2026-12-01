# FFDec エクスポート音声の整合性監査:
# inishie.swf 内の全 DefineSound について、定義ビット深度と
# ffdec_export/assets/sounds/*.wav の fmt 宣言を突き合わせ、
# 「8bit定義が16bit宣言+8bitデータの破損WAVになっている」ファイルを全洗い出しする。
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


def main():
    body = read_swf_body('inishie.swf')
    nbits = body[0] >> 3
    pos = ((5 + nbits * 4) + 7) // 8 + 4
    tags = list(parse_tags(body[pos:]))

    # SymbolClass: キャラクタID -> クラス名
    cid_to_name = {}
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
                cid_to_name[cid] = data[off:end].decode('utf-8', 'replace')
                off = end + 1

    # DefineSound のフォーマット情報
    defs = {}
    for code, data in tags:
        if code == 14:
            cid, = struct.unpack_from('<H', data, 0)
            flags = data[2]
            defs[cid] = {
                'fmt': flags >> 4,
                'rate': SOUND_RATE[(flags >> 2) & 3],
                'bits': 8 + ((flags >> 1) & 1) * 8,
                'samples': struct.unpack_from('<I', data, 3)[0],
                'bytes': len(data) - 7,
            }

    # エクスポート済み wav の fmt 宣言と突き合わせ
    import glob
    import os
    broken, ok, mismatch_other = [], [], []
    for path in sorted(glob.glob('ffdec_export/assets/sounds/*.wav')):
        base = os.path.basename(path)
        if '_' not in base:
            mismatch_other.append((base, '命名規約外（*_SndN.wav でない）'))
            continue
        sym_id = int(base.split('_', 1)[0])
        if sym_id not in defs:
            mismatch_other.append((base, 'SWFに定義なし'))
            continue
        d = defs[sym_id]
        b = open(path, 'rb').read()
        p = 12
        fmt = data_len = None
        while p + 8 <= len(b):
            cid = b[p:p + 4]
            sz, = struct.unpack_from('<I', b, p + 4)
            chunk = b[p + 8:p + 8 + sz]
            if cid == b'fmt ':
                fmt = struct.unpack_from('<HHIIHH', chunk, 0)
            elif cid == b'data':
                data_len = sz
            p += 8 + sz + (sz & 1)
        if fmt is None:
            mismatch_other.append((base, 'fmtチャンクなし'))
            continue
        wav_bits = fmt[5]
        wav_rate = fmt[2]
        if wav_bits == 16 and d['bits'] == 8:
            broken.append((base, d['fmt'], d['rate'], d['bits'], wav_rate, wav_bits, data_len))
        elif wav_bits == d['bits'] and wav_rate == d['rate']:
            ok.append(base)
        else:
            mismatch_other.append((base, f"swf(fmt={d['fmt']},{d['rate']}Hz,{d['bits']}bit) vs wav({wav_rate}Hz,{wav_bits}bit)"))

    print(f'整合: {len(ok)} 件')
    print(f'\n破損（SWF 8bit定義が 16bit宣言WAV化）: {len(broken)} 件')
    for row in broken:
        print(' ', row)
    if mismatch_other:
        print(f'\nその他の不一致: {len(mismatch_other)} 件')
        for row in mismatch_other[:20]:
            print(' ', row)
    return 0


if __name__ == '__main__':
    sys.exit(main())
