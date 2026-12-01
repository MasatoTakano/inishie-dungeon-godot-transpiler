using System.IO.Compression;
using System.Text;

namespace As3Transpiler.Runtime;

// flash.utils.ByteArray。置くのは原作が使うメンバーだけ（集計 §3: deflate・inflate・length の読取り・position の書込み・toString・
// writeMultiByte。Main.as:1760-1793 の compressData・unCompressData）と、mx.utils の Base64 の2クラスが使う writeByte・要素の読取り。
// 規則の根拠は ActionScript 3.0 Reference の ByteArray と、avmplus core/ByteArrayGlue.cpp（inflate・deflate・writeMultiByte の null）、
// 補助に Ruffle f442d833 core/src/avm2/bytearray.rs・core/src/avm2/globals/flash/utils/byte_array.rs。
[As3Package("flash.utils")]
public class ByteArray
{
    private byte[] _bytes = [];

    public uint length => (uint)_bytes.Length;

    // 読み書きの位置。長さを超える位置も持てる（書込みのときに 0 で伸びる。bytearray.rs の write_at）。
    public uint position { get; set; }

    // ホスト・Runtime の内部用: 中身の写し。
    public byte[] __as3_bytes => (byte[])_bytes.Clone();

    // Runtime の内部用（Base64Encoder の `data[i]`）。
    internal byte this[uint index] => _bytes[index];

    // 位置へ1バイト書き、位置を進める（下位 8 ビット。ActionScript 3.0 Reference の writeByte）。
    public void writeByte(int value) => Write([(byte)value]);

    // 文字列を charSet で符号化して書く。原作の charSet は "utf-8" だけ（Main.as:1769）。ほかの charSet は、名前の対応表
    // （Ruffle は encoding_rs の Encoding::for_label。byte_array.rs:647-683）を移していないので未実装。
    // null の value・charSet は TypeError #2007（avmplus core/ByteArrayGlue.cpp:2676-2681 の checkNull → kNullPointerError）。
    [As3PartialStub("utf-8 以外の charSet")]
    public void writeMultiByte(string value, string charSet)
    {
        if (value is null) throw new AsTypeError("Error #2007: Parameter value must be non-null.", 2007);
        if (charSet is null) throw new AsTypeError("Error #2007: Parameter charSet must be non-null.", 2007);
        if (!charSet.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
            throw new AsNotImplementedException($"ByteArray.writeMultiByte の charSet: {charSet}");
        Write(Encoding.UTF8.GetBytes(value));
    }

    // 中身の全体を UTF-8 の文字列にする（位置を見ない。byte_array.rs:207-246 to_string）。BOM で始まる中身（UTF-8 の BOM は除く・
    // UTF-16 の BOM は UTF-16 として読む）と、UTF-8 として正しくないバイト列の扱い（Flash Player の読替え）は移していないので未実装。
    // 移す元は avmplus core/ByteArrayGlue.cpp:2060-（_toString: UTF-8 の BOM は 3 バイトを除く、FE FF・FF FE は UTF-16、ほかは
    // tryFromSystemCodepage）。
    [As3PartialStub("BOM（UTF-8・UTF-16）で始まる中身")]
    [As3PartialStub("UTF-8 として正しくない中身")]
    public string toString()
    {
        if (_bytes is [0xEF, 0xBB, 0xBF, ..] or [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
            throw new AsNotImplementedException("ByteArray.toString の BOM つきの中身");
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(_bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new AsNotImplementedException("ByteArray.toString の UTF-8 として正しくない中身");
        }
    }

    public override string ToString() => toString();

    // 中身の全体を DEFLATE（RFC 1951。zlib のヘッダなし）で圧縮して置き換え、位置を末尾にする
    // （ActionScript 3.0 Reference の deflate。avmplus core/ByteArrayGlue.cpp:1136-1168 Compress・:1447 `m_position = 長さ`）。
    // 空の中身は何もしない（同 :1151 `if(origLen)`。位置もそのまま）。
    // 圧縮後のバイト列は実装（zlib の版と引数）で変わる。avmplus は zlib の `deflateInit2(Z_BEST_COMPRESSION, Z_DEFLATED, -15, 8,
    // Z_DEFAULT_STRATEGY)` と 1 回の `deflate(Z_FINISH)`（同 :1408-1413・:1438）。.NET の SmallestSize が同じバイト列を出すかは
    // 確かめていない（inflate すれば同じ中身に戻ることだけが決まる）。原作は結果を Base64 にしてサーバーへ送る（Main.as:1760-1777）。
    public void deflate()
    {
        if (_bytes.Length == 0) return;
        using var buffer = new MemoryStream();
        using (var stream = new DeflateStream(buffer, CompressionLevel.SmallestSize, leaveOpen: true)) stream.Write(_bytes);
        _bytes = buffer.ToArray();
        position = length;
    }

    // 中身の全体を DEFLATE として展開して置き換え、位置を 0 にする。規則は avmplus core/ByteArrayGlue.cpp:
    //  - 空の中身は何もしない（:1489 `if (origLen)`。位置もそのまま）。
    //  - zlib の inflate を、Z_OK の間くり返す（:1737-1743）。成功は、最終ブロックの終わり（Z_STREAM_END）まで読めたときだけ
    //    （:1767-1791。位置は 0）。その後ろのバイトは読まない。
    //  - ほか（形が正しくない・入力が途中で尽きた）は、中身と位置を元へ戻して IOError #2058（:1508-1524・:1792-1796。その型は
    //    原作にないので、番号を持つ Error にする）。
    // .NET の DeflateStream は、入力が途中で尽きても例外にせず、途中までの中身を返す（切替え
    // System.IO.Compression.UseStrictValidation はプロセス全体）。最終ブロックの終わりまで読めたかを確かめるために、自前で読む。
    public void inflate()
    {
        if (_bytes.Length == 0) return;
        try
        {
            _bytes = new Inflater(_bytes).Run();
        }
        catch (InvalidDataException)
        {
            throw new AsError("Error #2058: There was an error decompressing the data.", 2058);
        }
        position = 0;
    }

    // RFC 1951（DEFLATE）の展開。最終ブロックの終わりまで読めたら中身を返す（その後ろの入力は見ない）。入力が途中で尽きた・形が
    // 正しくないときは InvalidDataException。節は RFC 1951 のもの。
    private sealed class Inflater(byte[] input)
    {
        // 3.2.5: 長さの符号 257〜285 の基準の長さと追加のビット数、距離の符号 0〜29 の基準の距離と追加のビット数。
        private static readonly int[] LengthBase = [3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258];
        private static readonly int[] LengthExtra = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0];
        private static readonly int[] DistanceBase =
            [1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577];
        private static readonly int[] DistanceExtra = [0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13];
        // 3.2.7: 符号長の符号の長さが並ぶ順。
        private static readonly int[] CodeLengthOrder = [16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15];
        // 3.2.6: 固定ハフマンの符号長（リテラル・長さ 0〜287 と、距離 0〜29 の 5 ビット）。
        private static readonly Huffman FixedLiterals = new(Enumerable.Range(0, 288).Select(symbol => symbol < 144 ? 8 : symbol < 256 ? 9 : symbol < 280 ? 7 : 8).ToArray());
        private static readonly Huffman FixedDistances = new(Enumerable.Repeat(5, 30).ToArray());

        private readonly List<byte> _output = new();
        private int _at, _buffer, _count;

        private static InvalidDataException Invalid(string what) => new("DEFLATE として正しくない: " + what);

        // 3.2.3: ブロックの頭は BFINAL（1 ビット）と BTYPE（2 ビット）。最終ブロックの終わりで止まる。
        public byte[] Run()
        {
            bool final;
            do
            {
                final = Bits(1) == 1;
                switch (Bits(2))
                {
                    case 0: Stored(); break;
                    case 1: Compressed(FixedLiterals, FixedDistances); break;
                    case 2: Dynamic(); break;
                    default: throw Invalid("ブロックの種類 3");
                }
            } while (!final);
            return _output.ToArray();
        }

        // 3.1.1: ビットは、バイトの下位から詰める。要るだけのバイトしか読まない（残るのは、最後に読んだバイトの上位のビット）。
        private int Bits(int need)
        {
            int value = _buffer;
            while (_count < need)
            {
                if (_at == input.Length) throw Invalid("入力が途中で尽きた");
                value |= input[_at++] << _count;
                _count += 8;
            }
            _buffer = value >> need;
            _count -= need;
            return value & ((1 << need) - 1);
        }

        // 3.2.4: 非圧縮のブロック。バイトの境界まで捨て、LEN と、その 1 の補数 NLEN、LEN バイトの中身。
        private void Stored()
        {
            _buffer = _count = 0;
            if (input.Length - _at < 4) throw Invalid("入力が途中で尽きた");
            int length = input[_at] | input[_at + 1] << 8;
            if ((input[_at + 2] | input[_at + 3] << 8) != (~length & 0xFFFF)) throw Invalid("非圧縮のブロックの長さとその補数が合わない");
            _at += 4;
            if (input.Length - _at < length) throw Invalid("入力が途中で尽きた");
            _output.AddRange(new ArraySegment<byte>(input, _at, length));
            _at += length;
        }

        // 3.2.5: 圧縮のブロックの中身。256 未満はリテラル、256 はブロックの終わり、257〜285 は長さ（続けて距離）。
        private void Compressed(Huffman literals, Huffman distances)
        {
            while (true)
            {
                int symbol = literals.Decode(this);
                if (symbol == 256) return;
                if (symbol < 256)
                {
                    _output.Add((byte)symbol);
                    continue;
                }
                symbol -= 257;
                if (symbol >= LengthBase.Length) throw Invalid("長さの符号 286・287");
                int length = LengthBase[symbol] + Bits(LengthExtra[symbol]);
                symbol = distances.Decode(this);
                int distance = DistanceBase[symbol] + Bits(DistanceExtra[symbol]);
                if (distance > _output.Count) throw Invalid("出力の先頭より前を指す距離");
                for (int i = 0; i < length; i++) _output.Add(_output[^distance]);
            }
        }

        // 3.2.7: 動的ハフマンのブロック。符号長の符号（HCLEN 個の 3 ビット）で、リテラル・長さ（HLIT 個）と距離（HDIST 個）の符号長を読む。
        // 符号長の符号は完全な符号でなければならず、リテラル・長さと距離の符号は、不完全でよいのは長さ 1 の符号だけのとき（zlib の
        // inflate と同じ受理の範囲）。
        private void Dynamic()
        {
            int literalCount = Bits(5) + 257, distanceCount = Bits(5) + 1, codeCount = Bits(4) + 4;
            if (literalCount > 286 || distanceCount > 30) throw Invalid("符号の数が多すぎる");
            var lengths = new int[literalCount + distanceCount];
            var codeLengths = new int[19];
            for (int i = 0; i < codeCount; i++) codeLengths[CodeLengthOrder[i]] = Bits(3);
            var codes = new Huffman(codeLengths);
            if (codes.Left != 0) throw Invalid("符号長の符号が完全でない");
            for (int index = 0; index < lengths.Length;)
            {
                int symbol = codes.Decode(this);
                if (symbol < 16)
                {
                    lengths[index++] = symbol;
                    continue;
                }
                int repeated = 0, times;
                if (symbol == 16)
                {
                    if (index == 0) throw Invalid("くり返す前の符号長がない");
                    repeated = lengths[index - 1];
                    times = 3 + Bits(2);
                }
                else times = symbol == 17 ? 3 + Bits(3) : 11 + Bits(7);
                if (index + times > lengths.Length) throw Invalid("符号長のくり返しが多すぎる");
                while (times-- > 0) lengths[index++] = repeated;
            }
            if (lengths[256] == 0) throw Invalid("ブロックの終わりの符号がない");
            var literals = new Huffman(lengths.AsSpan(0, literalCount));
            var distances = new Huffman(lengths.AsSpan(literalCount));
            if (literals.Left < 0 || literals.Left > 0 && !literals.OnlyOneBit || distances.Left < 0 || distances.Left > 0 && !distances.OnlyOneBit)
                throw Invalid("符号長の組が符号にならない");
            Compressed(literals, distances);
        }

        // 3.2.2: 符号長から決まる正準のハフマン符号。長さごとの符号の数と、符号の順に並べた記号を持ち、1 ビットずつ読んで復号する。
        private sealed class Huffman
        {
            private readonly int[] _counts = new int[16];
            private readonly int[] _symbols;

            public Huffman(ReadOnlySpan<int> lengths)
            {
                _symbols = new int[lengths.Length];
                foreach (int length in lengths) _counts[length]++;
                // 余り: 0 は完全、正は不完全（使わない符号が残る）、負は過剰（符号にならない）。符号が 1 つもない組は完全として扱う
                // （その組で復号しようとすると、符号が見つからずに失敗する）。
                Left = 1;
                for (int length = 1; length <= 15 && Left >= 0; length++) Left = (Left << 1) - _counts[length];
                if (_counts[0] == lengths.Length) Left = 0;
                OnlyOneBit = _counts[0] + _counts[1] == lengths.Length;
                var offsets = new int[16];
                for (int length = 1; length < 15; length++) offsets[length + 1] = offsets[length] + _counts[length];
                for (int symbol = 0; symbol < lengths.Length; symbol++)
                    if (lengths[symbol] != 0) _symbols[offsets[lengths[symbol]]++] = symbol;
            }

            public int Left { get; }
            // 符号長が 0 か 1 だけの組。
            public bool OnlyOneBit { get; }

            public int Decode(Inflater reader)
            {
                int code = 0, first = 0, index = 0;
                for (int length = 1; length <= 15; length++)
                {
                    code |= reader.Bits(1);
                    int count = _counts[length];
                    if (code - count < first) return _symbols[index + (code - first)];
                    index += count;
                    first = first + count << 1;
                    code <<= 1;
                }
                throw Invalid("符号表にない符号");
            }
        }
    }

    private void Write(byte[] data)
    {
        long end = position + (long)data.Length;
        if (end > _bytes.Length) Array.Resize(ref _bytes, checked((int)end));
        data.CopyTo(_bytes, position);
        position = (uint)end;
    }
}

// mx.utils.Base64Encoder。原作の SWF に入っている Flex のクラス（ffdec_export/script/scripts/mx/utils/Base64Encoder.as）を、
// 原作が使うメンバー（insertNewLines・encodeBytes・toString。Main.as:1766-1774）について手で移したもの（設計 §4.7）。
[As3Package("mx.utils")]
public class Base64Encoder
{
    // Base64Encoder.as:9 newLine（静的。原作は書かない）・:15 ALPHABET_CHAR_CODES・:13 ESCAPE_CHAR_CODE。
    private const char NewLine = (char)10;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

    private readonly StringBuilder _buffer = new();
    private readonly int[] _work = new int[3];
    private uint _count;
    private uint _line;

    // :17
    public bool insertNewLines = true;

    // :86-115 encodeBytes。length が 0 なら全体。範囲の最後のバイトでは、3 バイトそろっていなくてもブロックを出す（:104 の
    // `_loc6_ - _loc5_ == 1`）。data の position は呼出しの前の値へ戻すので、ここでは動かさない。
    public void encodeBytes(ByteArray data, uint offset = 0, uint length = 0)
    {
        if (length == 0) length = data.length;
        uint end = offset + length;
        if (end > data.length) end = data.length;
        for (uint i = offset; i < end; i++)
        {
            _work[_count++] = data[i];
            if (_count == _work.Length || end - i == 1)
            {
                EncodeBlock();
                _count = 0;
                Array.Clear(_work);
            }
        }
    }

    // :139-142 toString → :117-126 flush（残りのブロックを出し、たまった文字列を返して、:128-137 reset で状態を初めへ戻す）。
    public string toString()
    {
        if (_count > 0) EncodeBlock();
        string result = _buffer.ToString();
        _buffer.Clear();
        _count = 0;
        _line = 0;
        Array.Clear(_work);
        return result;
    }

    public override string ToString() => toString();

    // :144-178 encodeBlock（改行は :170-177）。
    private void EncodeBlock()
    {
        _buffer.Append(Alphabet[(_work[0] & 0xFF) >> 2]);
        _buffer.Append(Alphabet[(_work[0] & 3) << 4 | (_work[1] & 0xF0) >> 4]);
        _buffer.Append(_count > 1 ? Alphabet[(_work[1] & 0x0F) << 2 | (_work[2] & 0xC0) >> 6] : '=');
        _buffer.Append(_count > 2 ? Alphabet[_work[2] & 0x3F] : '=');
        if (insertNewLines && (_line += 4) == 76)
        {
            _buffer.Append(NewLine);
            _line = 0;
        }
    }
}

// mx.utils.Base64Decoder（ffdec_export/script/scripts/mx/utils/Base64Decoder.as）。原作が使うメンバーは decode・toByteArray
// （Main.as:1785-1790）。
[As3Package("mx.utils")]
public class Base64Decoder
{
    private readonly int[] _work = new int[4];
    private ByteArray _data = new();
    private int _count;

    // Base64Decoder.as:31-70 decode。表（:11 inverse）にない文字は読み飛ばす。`=` は -1 として積み、4 つそろった所で、
    // 3 つ目・4 つ目が `=` なら残りの入力を読まずに終える（:56-65 の break）。
    public void decode(string encoded)
    {
        foreach (char unit in encoded)
        {
            if (unit == '=') _work[_count++] = -1;
            else
            {
                int value = Inverse(unit);
                if (value == 64) continue;
                _work[_count++] = value;
            }
            if (_count != 4) continue;
            _count = 0;
            _data.writeByte(_work[0] << 2 | (_work[1] & 0xFF) >> 4);
            if (_work[2] == -1) break;
            _data.writeByte(_work[1] << 4 | (_work[2] & 0xFF) >> 2);
            if (_work[3] == -1) break;
            _data.writeByte(_work[2] << 6 | _work[3]);
        }
    }

    // :102-107 toByteArray → :84-93 flush（積み残しがあれば Error）→ :72-82 drain（中身の写しを位置 0 で返す）→ :95-100 reset。
    // Error の文面は Flex の資源（utils の partialBlockDropped）で、原作の書出しに資源が入っていないので、Flex SDK の英語の文面を
    // 置いた（文面は確かめていない）。
    public ByteArray toByteArray()
    {
        if (_count > 0) throw new AsError($"A partial block ({_count} of 4 bytes) was dropped. Decoded data is probably truncated!");
        var result = _data;
        result.position = 0;
        _data = new ByteArray();
        _count = 0;
        return result;
    }

    // :11 inverse。表は 256 個で、Base64 の 64 文字の位置にその値、ほかは 64。表の外（文字コード 256 以上）は、原作では
    // `inverse[c]` が undefined になり、64 と等しくないので積まれて、ビット演算で 0 として働く。ここでは 0 を返して同じ結果にする。
    private static int Inverse(char unit) => unit switch
    {
        >= 'A' and <= 'Z' => unit - 'A',
        >= 'a' and <= 'z' => unit - 'a' + 26,
        >= '0' and <= '9' => unit - '0' + 52,
        '+' => 62,
        '/' => 63,
        < (char)256 => 64,
        _ => 0,
    };
}
