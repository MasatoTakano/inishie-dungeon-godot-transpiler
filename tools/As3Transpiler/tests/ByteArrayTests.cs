using System.IO.Compression;
using System.Text;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// flash.utils.ByteArray と mx.utils の Base64 の2クラス。原作の使用は Main.as:1760-1793（compressData・unCompressData）。
// 期待値: ByteArray は ActionScript 3.0 Reference と Ruffle f442d833（bytearray.rs・byte_array.rs）、inflate・deflate の規則は
// avmplus core/ByteArrayGlue.cpp（Compress :1136-1168・Uncompress :1474-1506・UncompressViaZlibVariant :1674-1797）、DEFLATE の
// バイト列は Python の zlib（raw deflate）で別に作った値、Base64 は RFC 4648 の検査用の値と原作の mx/utils/Base64*.as の規則。
public sealed class ByteArrayTests
{
    private static ByteArray Bytes(params byte[] values)
    {
        var bytes = new ByteArray();
        foreach (byte value in values) bytes.writeByte(value);
        return bytes;
    }

    [Fact]
    public void 書込みは位置から書いて位置を進め長さを伸ばす()
    {
        var bytes = new ByteArray();
        Assert.Equal((0u, 0u), (bytes.length, bytes.position));
        bytes.writeMultiByte("aあ", "utf-8");
        Assert.Equal((4u, 4u), (bytes.length, bytes.position));
        Assert.Equal(new byte[] { 0x61, 0xE3, 0x81, 0x82 }, bytes.__as3_bytes);
        // 位置を戻して書くと上書きする。writeByte は下位 8 ビット。
        bytes.position = 0;
        bytes.writeByte(0x141);
        Assert.Equal((4u, 1u), (bytes.length, bytes.position));
        Assert.Equal(0x41, bytes.__as3_bytes[0]);
        // 長さを超える位置へ書くと、間は 0 で伸びる。
        bytes.position = 6;
        bytes.writeByte(1);
        Assert.Equal(new byte[] { 0x41, 0xE3, 0x81, 0x82, 0, 0, 1 }, bytes.__as3_bytes);
        Assert.Equal(4d, AsOps.Get(Bytes(1, 2, 3, 4), "length"));
    }

    [Fact]
    public void toStringは位置によらず全体をUTF8として読む()
    {
        var bytes = new ByteArray();
        bytes.writeMultiByte("こんにちは hello", "UTF-8");
        Assert.Equal("こんにちは hello", bytes.toString());
        bytes.position = 3;
        Assert.Equal("こんにちは hello", bytes.toString());
        Assert.Equal("", new ByteArray().toString());
    }

    [Fact]
    public void 確かめていない形は未実装()
    {
        Assert.Throws<AsNotImplementedException>(() => new ByteArray().writeMultiByte("a", "shift_jis"));
        Assert.Throws<AsNotImplementedException>(() => Bytes(0xEF, 0xBB, 0xBF, 0x61).toString());
        Assert.Throws<AsNotImplementedException>(() => Bytes(0xFF, 0xFE, 0x61, 0x00).toString());
        Assert.Throws<AsNotImplementedException>(() => Bytes(0x61, 0xFF).toString());
    }

    // raw deflate の "hello" は cb 48 cd c9 c9 07 00（Python: zlib.compressobj(9, zlib.DEFLATED, -15)）。
    [Fact]
    public void inflateはDEFLATEを展開して位置を零にする()
    {
        var bytes = Bytes(0xCB, 0x48, 0xCD, 0xC9, 0xC9, 0x07, 0x00);
        Assert.Equal(7u, bytes.position);
        bytes.inflate();
        Assert.Equal((5u, 0u), (bytes.length, bytes.position));
        Assert.Equal("hello", bytes.toString());
    }

    // Python の zlib が作った "こんにちは hello"（UTF-8）の raw deflate。
    [Fact]
    public void inflateは別の実装が作ったDEFLATEを展開する()
    {
        var bytes = Bytes(Convert.FromHexString("7bdc38f971d3e4c78dab1f372e7cdcb85e21233527271f00"));
        bytes.inflate();
        Assert.Equal("こんにちは hello", bytes.toString());
    }

    // 形の正しくない中身（Python の zlib が失敗にする形）: ブロックの種類 3、非圧縮ブロックの長さとその補数の不一致、
    // 出力の先頭より前を指す距離。失敗のときは、中身と位置を元へ戻す（avmplus core/ByteArrayGlue.cpp:1508-1524）。
    [Theory]
    [InlineData("ffffff")]
    [InlineData("07")]
    [InlineData("010500000068656c6c6f")]
    [InlineData("0302")]
    public void inflateは展開できない中身でError2058にし中身と位置を変えない(string hex)
    {
        var bytes = Bytes(Convert.FromHexString(hex));
        bytes.position = 1;
        var error = Assert.Throws<AsError>(() => bytes.inflate());
        Assert.Equal(2058, error.errorID);
        Assert.Equal((hex, 1u), (Convert.ToHexString(bytes.__as3_bytes).ToLowerInvariant(), bytes.position));
    }

    // 途中で切れた中身は、最終ブロックの終わりまで読めないので Error #2058（avmplus は、zlib の inflate が Z_STREAM_END を返したとき
    // だけ成功にする。core/ByteArrayGlue.cpp:1737-1743・:1767-1797）。"hello" と、複数ブロックの中身の、全部の短い接頭辞で確かめる。
    // .NET の DeflateStream は、入力が尽きても例外にしない（途中までの中身を返す）。
    [Theory]
    [InlineData("cb48cdc9c90700")]
    [InlineData("4a4c840100000000ffff4b4a4e024300")]
    public void inflateは途中で切れた中身でError2058にし中身と位置を変えない(string hex)
    {
        var whole = Convert.FromHexString(hex);
        for (int length = 1; length < whole.Length; length++)
        {
            var bytes = Bytes(whole[..length]);
            var error = Assert.Throws<AsError>(() => bytes.inflate());
            Assert.Equal(2058, error.errorID);
            Assert.Equal((hex[..(length * 2)], (uint)length), (Convert.ToHexString(bytes.__as3_bytes).ToLowerInvariant(), bytes.position));
        }
    }

    // RFC 1951 の 3 種のブロック（非圧縮・固定ハフマン・動的ハフマン）と、複数ブロック。バイト列は Python の zlib で作った
    // （非圧縮は level 0、動的は level 9 で `bytes((i*i) % 251 % 23 + 97 for i in range(400))`、複数は Z_FULL_FLUSH で区切った
    // "aaaaaaaaaa" と "bcbcbcbc"）。
    [Fact]
    public void inflateは非圧縮と動的ハフマンと複数ブロックを展開する()
    {
        var stored = Bytes(Convert.FromHexString("011200edff68656c6c6f2073746f72656420626c6f636b"));
        stored.inflate();
        Assert.Equal("hello stored block", stored.toString());

        var dynamic = Bytes(Convert.FromHexString("cdcf599260210844d1b522e0888203bafd7add11b587facdc88f7321709d3868f79252e93b1a6f49c4b10c2fa7069faafb4543cdb0d75c8fe5355ca3e62a0b9a0bbae99897fa15dada5a578f0367c6771c623bd93bc3bd806592a5675dba398fa009ce5a079286c1fe7f7ec96816fcf7e6eef9b4087e1ee6cf175d7b6bba496ea73b879aa37883251f642c6c4ff87dbc0d59d1e2dbaad3433dc547894c49365bfc6da4cf5739c05f4cff01"));
        dynamic.inflate();
        Assert.Equal(Enumerable.Range(0, 400).Select(i => (byte)(i * i % 251 % 23 + 97)).ToArray(), dynamic.__as3_bytes);
        Assert.Equal(0u, dynamic.position);

        var several = Bytes(Convert.FromHexString("4a4c840100000000ffff4b4a4e024300"));
        several.inflate();
        Assert.Equal("aaaaaaaaaabcbcbcbc", several.toString());
    }

    // 最終ブロックの終わりの後ろのバイトは読まない（zlib の inflate は Z_STREAM_END で止まる。avmplus :1737-1743）。
    [Fact]
    public void inflateは最終ブロックの後ろのバイトを読まない()
    {
        var bytes = Bytes(0xCB, 0x48, 0xCD, 0xC9, 0xC9, 0x07, 0x00, 0xFF, 0xEE);
        bytes.inflate();
        Assert.Equal("hello", bytes.toString());
    }

    // 空の中身は、展開も圧縮も何もしない（avmplus core/ByteArrayGlue.cpp:1489・:1151 の `if (origLen)`。位置もそのまま）。
    [Fact]
    public void 空の中身のinflateとdeflateは何もしない()
    {
        var bytes = new ByteArray { position = 3 };
        bytes.inflate();
        Assert.Equal((0u, 3u), (bytes.length, bytes.position));
        bytes.deflate();
        Assert.Equal((0u, 3u), (bytes.length, bytes.position));
    }

    // null の value・charSet は TypeError #2007（avmplus core/ByteArrayGlue.cpp:2676-2681 の checkNull）。
    [Fact]
    public void writeMultiByteのnullはTypeError2007()
    {
        var bytes = new ByteArray();
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => bytes.writeMultiByte(null!, "utf-8")).errorID);
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => bytes.writeMultiByte("a", null!)).errorID);
        Assert.Equal(0u, bytes.length);
    }

    // deflate のバイト列そのものは実装で変わるので比べない。別の入口（System.IO.Compression）で展開して元へ戻ることを確かめる。
    [Fact]
    public void deflateは全体を圧縮して位置を末尾にし展開すると元へ戻る()
    {
        string text = string.Concat(Enumerable.Repeat("1,2,3,", 50));
        var bytes = new ByteArray();
        bytes.writeMultiByte(text, "utf-8");
        bytes.position = 2;
        bytes.deflate();
        Assert.Equal(bytes.length, bytes.position);
        Assert.True(bytes.length < 300);
        using var output = new MemoryStream();
        using (var stream = new DeflateStream(new MemoryStream(bytes.__as3_bytes), CompressionMode.Decompress)) stream.CopyTo(output);
        Assert.Equal(text, Encoding.UTF8.GetString(output.ToArray()));
        bytes.inflate();
        Assert.Equal(text, bytes.toString());
    }

    // ---- mx.utils.Base64Encoder（RFC 4648 §10 の検査用の値）
    [Theory]
    [InlineData("", "")]
    [InlineData("f", "Zg==")]
    [InlineData("fo", "Zm8=")]
    [InlineData("foo", "Zm9v")]
    [InlineData("foob", "Zm9vYg==")]
    [InlineData("fooba", "Zm9vYmE=")]
    [InlineData("foobar", "Zm9vYmFy")]
    public void Base64Encoderはバイト列を符号化する(string text, string expected)
    {
        var encoder = new Base64Encoder { insertNewLines = false };
        encoder.encodeBytes(Bytes(Encoding.ASCII.GetBytes(text)));
        Assert.Equal(expected, encoder.toString());
    }

    // 原作 mx/utils/Base64Encoder.as:86-115（encodeBytes）・:117-126（flush）・:139-142（toString）。
    [Fact]
    public void Base64Encoderは範囲を符号化しdataの位置を変えずtoStringで初めへ戻る()
    {
        var data = Bytes(Encoding.ASCII.GetBytes("foobar"));
        data.position = 4;
        var encoder = new Base64Encoder { insertNewLines = false };
        encoder.encodeBytes(data, 1, 2);            // "oo"
        Assert.Equal(4u, data.position);
        Assert.Equal("b28=", encoder.toString());
        Assert.Equal("", encoder.toString());       // toString は状態を初めへ戻す
        encoder.encodeBytes(data, 4, 100);          // 末尾を超える長さは末尾まで（"ar"）
        Assert.Equal("YXI=", encoder.toString());
        // 範囲の最後のバイトでは、3 バイトそろっていなくてもブロックを出す（:109）。呼出しをまたいでつながらない。
        encoder.encodeBytes(data, 0, 1);
        encoder.encodeBytes(data, 1, 1);
        Assert.Equal("Zg==bw==", encoder.toString());
    }

    // :170-177: insertNewLines が true（既定）なら、76 文字ごとに改行（文字コード 10）を入れる。期待値は Python の base64。
    [Fact]
    public void Base64Encoderは既定で七十六文字ごとに改行を入れる()
    {
        var encoder = new Base64Encoder();
        Assert.True(encoder.insertNewLines);
        encoder.encodeBytes(Bytes(Enumerable.Range(0, 57).Select(i => (byte)i).ToArray()));
        Assert.Equal("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8gISIjJCUmJygpKissLS4vMDEyMzQ1Njc4\n", encoder.toString());
    }

    // 行の文字数（_line）は呼出しをまたいで続き、2 行目の後にも改行を入れる（:23・:170-177。toString の reset :128-137 で 0 に戻る）。
    // 0〜116 の 117 バイトを 30 バイトと 87 バイトに分けて渡す。期待値は Python の base64（76 文字ごとに改行）。
    [Fact]
    public void Base64Encoderの改行の位置は呼出しをまたいで数え二行目以降にも入る()
    {
        var data = Bytes(Enumerable.Range(0, 117).Select(i => (byte)i).ToArray());
        var encoder = new Base64Encoder();
        encoder.encodeBytes(data, 0, 30);
        encoder.encodeBytes(data, 30, 87);
        Assert.Equal("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8gISIjJCUmJygpKissLS4vMDEyMzQ1Njc4\n"
            + "OTo7PD0+P0BBQkNERUZHSElKS0xNTk9QUVJTVFVWV1hZWltcXV5fYGFiY2RlZmdoaWprbG1ub3Bx\ncnN0", encoder.toString());
        // toString の後は行の文字数も初めへ戻る（次の 57 バイトの後に改行が入る）。
        encoder.encodeBytes(data, 0, 57);
        Assert.EndsWith("Njc4\n", encoder.toString());
    }

    // ---- mx.utils.Base64Decoder（原作 mx/utils/Base64Decoder.as:31-70 decode・:102-107 toByteArray）
    [Theory]
    [InlineData("Zg==", "f")]
    [InlineData("Zm8=", "fo")]
    [InlineData("Zm9vYmFy", "foobar")]
    [InlineData("Zm9v\nYm Fy", "foobar")]      // 表にない文字は読み飛ばす
    [InlineData("Zg==Zm9v", "f")]             // `=` を含むブロックの後は読まない
    // 表の外の文字（文字コード 256 以上）: 原作は `inverse[c]` が undefined で、64 と等しくないので積み、ビット演算で 0 として働く
    // （:45-49・:53-66）。"Zm9" の 3 つ（25・38・61）と 0 で、0x66・0x6F・0x40。
    [InlineData("Zm9\u3042", "fo@")]
    [InlineData("", "")]
    public void Base64Decoderは文字列を復号し位置零のByteArrayを返す(string encoded, string expected)
    {
        var decoder = new Base64Decoder();
        decoder.decode(encoded);
        var bytes = decoder.toByteArray();
        Assert.Equal(0u, bytes.position);
        Assert.Equal(expected, bytes.toString());
    }

    [Fact]
    public void Base64Decoderは積み残しのあるtoByteArrayでErrorにしtoByteArrayの後は空へ戻る()
    {
        var decoder = new Base64Decoder();
        decoder.decode("Zm9");
        Assert.Throws<AsError>(() => decoder.toByteArray());
        var again = new Base64Decoder();
        again.decode("Zm9v");
        Assert.Equal("foo", again.toByteArray().toString());
        Assert.Equal(0u, again.toByteArray().length);
        // 分けて渡してもつながる。
        again.decode("Zm");
        again.decode("9v");
        Assert.Equal("foo", again.toByteArray().toString());
    }

    // 原作 Main.as:1760-1793 の compressData → unCompressData の流れ（`+`・`=` の置換は xReplace で、ここでは通さない）。
    [Fact]
    public void 原作の圧縮と復元の流れで元の文字列へ戻る()
    {
        string text = "1,2,3,あいう,-5,0.5";
        var packed = new ByteArray();
        var encoder = new Base64Encoder { insertNewLines = false };
        packed.writeMultiByte(text, "utf-8");
        packed.deflate();
        packed.position = 0;
        encoder.encodeBytes(packed, 0, packed.length);
        string encoded = encoder.toString();

        var decoder = new Base64Decoder();
        decoder.decode(encoded);
        var unpacked = decoder.toByteArray();
        unpacked.inflate();
        Assert.Equal(text, unpacked.toString());
    }
}
