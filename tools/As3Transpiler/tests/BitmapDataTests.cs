using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 期待値は AIR の BitmapData 仕様と、Ruffle f442d833 の式（blend_over、round_to_even、ToInt32）を
// Python で別実装して計算した固定画素（tests 外の一時スクリプト。ランタイム自身からは作らない）。
// 透過画像への中間αの格納式は未確定のため、中間αの画素は格納値（乗算済みARGB）を直接供給する。
public sealed class BitmapDataTests
{
    private static BitmapData Pixels(FlashEnvironment environment, int width, int height, params uint[] premultiplied) =>
        BitmapData.FromEmbeddedSymbol(environment, width, height, premultiplied);

    private static uint[] Row(BitmapData bitmap, int y) => Enumerable.Range(0, bitmap.width).Select(x => bitmap.ReadStored(x, y)).ToArray();

    [Fact]
    public void 構築はAS3既定値と寸法と環境内の連番識別子を持ちrectは毎回新しい()
    {
        var environment = new FlashEnvironment();
        var first = new BitmapData(environment, 2, 1);
        var parent = new BitmapData(environment, 480, 360, false, 0);
        Assert.Equal((1, 2, 2, 1, true), (first.Id, parent.Id, first.width, first.height, first.Transparent));
        Assert.Equal(0xFFFFFFFFu, first.ReadStored(1, 0));
        Assert.Equal((480, 360, false, 0xFF000000u), (parent.width, parent.height, parent.Transparent, parent.ReadStored(479, 359)));
        Assert.Equal(1, new BitmapData(new FlashEnvironment(), 1, 1).Id);
        var rect = first.rect;
        Assert.NotSame(rect, first.rect);
        Assert.Equal((0d, 0d, 2d, 1d), (rect.x, rect.y, rect.width, rect.height));
        Assert.Empty(environment.Records);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, -1)]
    public void 寸法が零以下はArgumentErrorの2015(int width, int height) =>
        Assert.Equal(2015, Assert.Throws<AsArgumentError>(() => new BitmapData(new FlashEnvironment(), width, height)).errorID);

    // AS3 は寸法を先に検査する（Ruffle bitmap_data.rs:91-150 init の is_size_valid → Error 2015）。
    [Fact]
    public void 寸法零と中間αの塗りが重なると寸法の検査が先でArgumentErrorになる() =>
        Assert.Equal(2015, Assert.Throws<AsArgumentError>(() => new BitmapData(new FlashEnvironment(), 0, 1, true, 0x9BB9B9B9)).errorID);

    // 寸法の ArgumentError は AS3 の Error なので、生成物の catch (e:Error) が受ける（未実装の例外は受けない）。
    [Fact]
    public void 寸法のArgumentErrorは動的な構築でもAS3のErrorのまま届く()
    {
        var error = Assert.Throws<AsArgumentError>(() => AsOps.Construct(AsClass.Of<BitmapData>(), new FlashEnvironment(), 0, 0));
        Assert.Equal((2015, "ArgumentError"), (error.errorID, error.name));
        Assert.True(AsError.TryWrap(error, out var wrapped));
        Assert.Same(error, wrapped);
    }

    [Fact]
    public void 透過画像のα零は色成分を失いα255はそのまま格納し不透明画像はαを255にする()
    {
        var environment = new FlashEnvironment();
        Assert.Equal(0x00000000u, new BitmapData(environment, 1, 1, true, 0x00FFFFFF).ReadStored(0, 0));
        Assert.Equal(0xFF123456u, new BitmapData(environment, 1, 1, true, 0xFF123456).ReadStored(0, 0));
        // 不透明画像はαを255へ置き換え、色成分はそのまま。
        Assert.Equal(0xFFFFFFFFu, new BitmapData(environment, 1, 1, false, 0x80FFFFFF).ReadStored(0, 0));
        var opaque = new BitmapData(environment, 1, 1, false, 0);
        opaque.fillRect(new Rectangle(0, 0, 1, 1), 0x80FF0000);
        Assert.Equal(0xFFFF0000u, opaque.ReadStored(0, 0));
        var transparent = new BitmapData(environment, 1, 1, true, 0xFF000000);
        transparent.fillRect(new Rectangle(0, 0, 1, 1), 0x00FFFFFF);
        Assert.Equal(0u, transparent.ReadStored(0, 0));
    }

    // ---- getPixel（plan「真エンディング」Task 2。設計 §4.4 の getPixel の行）。operations.rs:129-137 get_pixel: 範囲外は 0。格納値を
    // to_un_multiplied_alpha（bitmap_data.rs:112-152 の表 FLASH_PREMUL_FACTOR と (c × 係数 + 0x8000) >> 16）で非乗算へ戻し、α を落とす。
    // 期待値は、Ruffle の表を写した Python の別実装で計算した（tests 外の一時スクリプト）。

    [Fact]
    public void getPixelは非乗算RGBを返し範囲外は零()
    {
        var environment = new FlashEnvironment();
        var bitmap = Pixels(environment, 3, 1, 0x00000000, 0xFFF0E0D0, 0x9B717171);
        Assert.Equal(0u, bitmap.getPixel(0, 0));
        Assert.Equal(0xF0E0D0u, bitmap.getPixel(1, 0));
        Assert.Equal(0u, bitmap.getPixel(-1, 0));
        Assert.Equal(0u, bitmap.getPixel(3, 0));
        Assert.Equal(0u, bitmap.getPixel(0, 1));
        Assert.Equal(0xBABABAu, bitmap.getPixel(2, 0));  // α 155 の係数 107766: 113 → 186
        Assert.Equal(0x123456u, new BitmapData(environment, 1, 1, false, 0xFF123456).getPixel(0, 0));
    }

    // 表の端（α 1 の係数 16678912・α 254 の係数 65791）と、α 0・255 が今と同じこと（係数 0 は 0、係数 65408 は全部の成分で恒等:
    // c × 65408 + 0x8000 = 65536c + (32768 − 128c)）。
    [Fact]
    public void getPixelの中間αは表で非乗算へ戻しα0とα255は今と同じ()
    {
        var environment = new FlashEnvironment();
        var ends = Pixels(environment, 3, 1, 0x01010001, 0xFEFE8001, 0x00000000);
        Assert.Equal(0xFF00FFu, ends.getPixel(0, 0));  // α 1: 1 → 255、0 → 0
        Assert.Equal(0xFF8001u, ends.getPixel(1, 0));  // α 254: 254 → 255、128 → 128、1 → 1
        Assert.Equal(0u, ends.getPixel(2, 0));
        var transparent = Pixels(environment, 256, 1, Enumerable.Range(0, 256).Select(c => 0xFF000000 | (uint)c * 0x010101).ToArray());
        var opaque = new BitmapData(environment, 256, 1, false, 0);
        for (int c = 0; c < 256; c++) opaque.setPixel(c, 0, (uint)c * 0x010101);
        for (int c = 0; c < 256; c++)
            Assert.Equal(((uint)c * 0x010101, (uint)c * 0x010101), (transparent.getPixel(c, 0), opaque.getPixel(c, 0)));
    }

    // Flash Player の出力（Ruffle のテスト tests/tests/swfs/avm1/bitmap_data_thorough/merge の output.txt。Ruffle の CONTRIBUTING.md の定めで
    // Flash Player の trace の出力）の getPixel32 の RGB。画像は Test.as と同じ AS3 の値で作る（格納は Store。Flash と同じ式）。
    //   α 170: 先 new BitmapData(3, 3, true, 0xAABBCCDD) の触らない画素は 0xaabbccdc（output.txt:5 ほか）。
    //   α 18: 元 new BitmapData(3, 3, true, 0x12345678) の触らない画素は出力に無いので、元の α を写す merge（α の乗数 256）の結果を使う。
    //   結果の ARGB（元の非乗算 (57, 85, 113)・先の非乗算 (187, 204, 220) の Ruffle の merge の式。Task 1 の切り捨て）を格納した画素は、
    //   乗数 (32, 64, 128) で 0x12AAAEA6 → 0x12aaaaaa（output.txt:58-63）、(10, 64, 128) で 0x12B5AEA6 → 0x12b8aaaa（:258-263）、
    //   (32, 64, 0) で 0x12AAAEDC → 0x12aaaae3（:378-383）。
    [Theory]
    [InlineData(0xAABBCCDDu, 0xBBCCDCu)]
    [InlineData(0x12AAAEA6u, 0xAAAAAAu)]
    [InlineData(0x12B5AEA6u, 0xB8AAAAu)]
    [InlineData(0x12AAAEDCu, 0xAAAAE3u)]
    public void getPixelの中間αはFlashの出力のgetPixel32のRGBと同じ(uint color, uint expected) =>
        Assert.Equal(expected, new BitmapData(new FlashEnvironment(), 3, 3, true, color).getPixel(1, 1));

    // 原作 BurnDraw.as:58-66 の形: 3 px おきに getPixel を読み、0 でない値で止める。燃えたユルグシアの胴は α 243 の画素に当たる
    // （plan「真エンディング」§1 の「条件で止まる（1）」）。中間αの画素も値を返す（α 243 の係数 68603: 64 → 67、32 → 33、16 → 17）。
    [Fact]
    public void BurnDrawの形でα243の画素を読むと零でない値を返す()
    {
        var image = Pixels(new FlashEnvironment(), 1, 7, 0, 0, 0, 0, 0, 0, 0xF3402010);
        uint value = 0;
        int y = 0;
        for (; y < 7; y += 3)
        {
            value = image.getPixel(0, y);
            if (value != 0) break;
        }
        Assert.Equal((6, 0x432111u), (y, value));
    }

    [Fact]
    public void 埋込みシンボルは透過で乗算済みの格納値をそのまま持ち不正値を拒否する()
    {
        var environment = new FlashEnvironment();
        var symbol = Pixels(environment, 2, 1, 0x9B717171, 0x00000000);
        Assert.True(symbol.Transparent);
        Assert.Equal(new[] { 0x9B717171u, 0u }, Row(symbol, 0));
        Assert.Throws<ArgumentException>(() => Pixels(environment, 1, 1, 0x10FF0000));
        Assert.Throws<ArgumentException>(() => Pixels(environment, 2, 1, 0));
    }

    [Fact]
    public void fillRectは座標を偶数丸めし範囲外を切り取り記録は呼出し時の値を保つ()
    {
        var environment = new FlashEnvironment();
        var bitmap = new BitmapData(environment, 4, 3, false, 0);
        var rect = new Rectangle(0.5, 0.5, 2, 1);
        bitmap.fillRect(rect, 0xFF0000FF);
        rect.x = 99;
        Assert.Equal(new[] { 0xFF0000FFu, 0xFF0000FF, 0xFF000000, 0xFF000000 }, Row(bitmap, 0));
        Assert.Equal(new[] { 0xFF0000FFu, 0xFF0000FF, 0xFF000000, 0xFF000000 }, Row(bitmap, 1));
        // x=round(1.5)=2、x+width=round(2.5)=2 で幅0。
        bitmap.fillRect(new Rectangle(1.5, 0, 1, 3), 0xFFFFFFFF);
        bitmap.fillRect(new Rectangle(-1, 2, 2, 5), 0xFF00FF00);
        Assert.Equal(new[] { 0xFF00FF00u, 0xFF000000, 0xFF000000, 0xFF000000 }, Row(bitmap, 2));
        Assert.Equal(new FlashRecord[]
        {
            new FillRectCall(bitmap.Id, new RectangleValue(0.5, 0.5, 2, 1), 0xFF0000FF),
            new FillRectCall(bitmap.Id, new RectangleValue(1.5, 0, 1, 3), 0xFFFFFFFF),
            new FillRectCall(bitmap.Id, new RectangleValue(-1, 2, 2, 5), 0xFF00FF00),
        }, environment.Records);
        Assert.Throws<AsNotImplementedException>(() => bitmap.fillRect(new Rectangle(0, 0, -1, 1), 0));
        Assert.Throws<AsNotImplementedException>(() => bitmap.fillRect(new Rectangle(double.NaN, 0, 1, 1), 0));
        Assert.Equal(3, environment.Records.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 透過元から不透明先へのcopyPixelsはmergeAlphaによらず背景へ合成しαを255にする(bool mergeAlpha)
    {
        var environment = new FlashEnvironment();
        var target = new BitmapData(environment, 3, 1, false, 0xFF336699);
        var source = Pixels(environment, 3, 1, 0x00000000, 0x9B717171, 0xFF808080);
        target.copyPixels(source, new Rectangle(0, 0, 3, 1), new Point(0, 0), null, null, mergeAlpha);
        Assert.Equal(new[] { 0xFF336699u, 0xFF8599AD, 0xFF808080 }, Row(target, 0));
    }

    // Ruffle回帰テスト avm2/bitmapdata_copypixels の期待画像（commit e46d1642「Use output from Flash Player」）の
    // plop(stage,410,20,true,false,…)：赤の不透明先へ透過元を3引数copyPixels。dest(12,12)=(223,36,36)、dest(17,17)=(108,91,147)。
    // 元の格納値は Ruffle tests の Test.as の plop にある new BitmapData(80,20,true,0x44888888)・fillRect(0xAA2288DD) の結果。
    // 先の G/B は0なので出力の G/B が元の格納値そのもの（0x44→36/36、0xAA→91/147）。α 0x44 の R は G/B と同じ
    // 0x88 なので36。α 0xAA の画素の R=23 は出力 R=108 から合成式で逆算した値で、独立した照合ではない。
    [Fact]
    public void FlashPlayer出力画像と同じく透過元は不透明の赤背景へ合成される()
    {
        var environment = new FlashEnvironment();
        var dest = new BitmapData(environment, 100, 100, false, 0xBBFF0000);
        var stored = Enumerable.Repeat(0x44242424u, 80 * 20).ToArray();
        for (var y = 5; y < 15; y++)
            for (var x = 5; x < 15; x++)
                stored[y * 80 + x] = 0xAA175B93;
        var src = Pixels(environment, 80, 20, stored);
        dest.copyPixels(src, new Rectangle(0, 0, 80, 20), new Point(10, 10));
        Assert.Equal(0xFFFF0000u, dest.ReadStored(2, 2));
        Assert.Equal(0xFFDF2424u, dest.ReadStored(12, 12));
        Assert.Equal(0xFF6C5B93u, dest.ReadStored(17, 17));
    }

    [Fact]
    public void 透過先へのcopyPixelsはmergeAlpha偽で格納値を複写し真で合成してαを残す()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 2, 1, 0x00000000, 0x9B717171);
        var copied = Pixels(environment, 2, 1, 0x80800000, 0x80800000);
        copied.copyPixels(source, new Rectangle(0, 0, 2, 1), new Point(0, 0));
        Assert.Equal(new[] { 0u, 0x9B717171 }, Row(copied, 0));
        var merged = Pixels(environment, 2, 1, 0x80800000, 0x80800000);
        merged.copyPixels(source, new Rectangle(0, 0, 2, 1), new Point(0, 0), null, null, true);
        Assert.Equal(new[] { 0x80800000u, 0xCDA37171 }, Row(merged, 0));
        var opaqueSource = new BitmapData(environment, 1, 1, false, 0xFF123456);
        var fromOpaque = new BitmapData(environment, 1, 1, true, 0);
        fromOpaque.copyPixels(opaqueSource, opaqueSource.rect, new Point(), null, null, true);
        Assert.Equal(0xFF123456u, fromOpaque.ReadStored(0, 0));
    }

    [Fact]
    public void copyPixelsは元と先の範囲外を切り取り先座標はToInt32で零方向へ切り捨てる()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 3, 1, 0xFF0000AA, 0xFF0000BB, 0xFF0000CC);
        var clipped = new BitmapData(environment, 3, 1, false, 0);
        clipped.copyPixels(source, new Rectangle(1, 0, 5, 1), new Point(-1, 0));
        Assert.Equal(new[] { 0xFF0000CCu, 0xFF000000, 0xFF000000 }, Row(clipped, 0));
        var truncated = new BitmapData(environment, 3, 1, false, 0);
        truncated.copyPixels(source, new Rectangle(0, 0, 1, 1), new Point(-0.5, 0));
        truncated.copyPixels(source, new Rectangle(2, 0, 1, 1), new Point(1.9, 0.9));
        Assert.Equal(new[] { 0xFF0000AAu, 0xFF0000CC, 0xFF000000 }, Row(truncated, 0));
        // 元矩形は x=round(0.5)=0、x+width=round(1.5)=2 の2画素。
        var rounded = new BitmapData(environment, 3, 1, false, 0);
        rounded.copyPixels(source, new Rectangle(0.5, 0, 1, 1), new Point(1, 0));
        Assert.Equal(new[] { 0xFF000000u, 0xFF0000AA, 0xFF0000BB }, Row(rounded, 0));
    }

    [Fact]
    public void alpha画像が元と同一で同原点の形は通常形と同じ合成で引数を記録する()
    {
        var environment = new FlashEnvironment();
        var text = Pixels(environment, 2, 1, 0x00000000, 0x9B717171);
        var window = new BitmapData(environment, 2, 1, false, 0xFF336699);
        var alphaPoint = new Point(0, 0);
        window.copyPixels(text, new Rectangle(0, 0, 2, 1), new Point(0, 0), text, alphaPoint, true);
        alphaPoint.x = 5;
        Assert.Equal(new[] { 0xFF336699u, 0xFF8599AD }, Row(window, 0));
        Assert.Equal(new CopyPixelsCall(window.Id, text.Id, new RectangleValue(0, 0, 2, 1), new PointValue(0, 0), text.Id, new PointValue(0, 0), true),
            Assert.Single(environment.Records));
    }

    [Fact]
    public void 対象外のcopyPixelsの形は明示的に失敗し記録しない()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 2, 1, 0, 0);
        var target = new BitmapData(environment, 2, 1);
        Assert.Throws<AsNotImplementedException>(() => target.copyPixels(source, source.rect, new Point(), target, new Point(), true));
        Assert.Throws<AsNotImplementedException>(() => target.copyPixels(target, target.rect, new Point(1, 0)));
        Assert.Throws<AsNotImplementedException>(() => target.copyPixels(source, new Rectangle(double.PositiveInfinity, 0, 1, 1), new Point()));
        Assert.Empty(environment.Records);
    }

    // 画像識別子と記録は環境ごと。別環境の画像を混ぜると記録の識別子が曖昧になるため受け付けない。
    [Fact]
    public void 別環境の画像を元にしたcopyPixelsとdrawは明示的に失敗し描画も記録もしない()
    {
        var environment = new FlashEnvironment();
        var other = new FlashEnvironment();
        var foreign = Pixels(other, 1, 1, 0xFF102030);
        var target = new BitmapData(environment, 1, 1, true, 0);
        Assert.Throws<AsNotImplementedException>(() => target.copyPixels(foreign, foreign.rect, new Point()));
        Assert.Throws<AsNotImplementedException>(() => target.copyPixels(foreign, foreign.rect, new Point(), foreign, new Point(), true));
        Assert.Throws<AsNotImplementedException>(() => target.draw(foreign));
        Assert.Equal(0u, target.ReadStored(0, 0));
        Assert.Empty(environment.Records);
        Assert.Empty(other.Records);
    }

    [Fact]
    public void 透明先へのdrawは整数倍の最近傍で乗算済み値を複製しclipRectで切り取る()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 2, 1, 0xFF102030, 0x9B717171);
        var matrix = new Matrix(1, 0, 0, 1, 0, 0);
        matrix.scale(3, 3);
        var whole = new BitmapData(environment, 6, 3, true, 0);
        whole.draw(source, matrix, new ColorTransform(1, 1, 1, 1, 0, 0, 0, 0), BlendMode.NORMAL, new Rectangle(0, 0, 6, 3), false);
        for (var y = 0; y < 3; y++)
            Assert.Equal(new[] { 0xFF102030u, 0xFF102030, 0xFF102030, 0x9B717171, 0x9B717171, 0x9B717171 }, Row(whole, y));
        var clipped = new BitmapData(environment, 6, 3, true, 0);
        clipped.draw(source, matrix, null, null, new Rectangle(2, 1, 3, 1));
        Assert.Equal(new uint[6], Row(clipped, 0));
        Assert.Equal(new uint[] { 0, 0, 0xFF102030, 0x9B717171, 0x9B717171, 0 }, Row(clipped, 1));
        Assert.Equal(new uint[6], Row(clipped, 2));
        matrix.scale(2, 2);
        Assert.Equal(new DrawCall(whole.Id, source.Id, new MatrixValue(3, 0, 0, 3, 0, 0), new ColorTransformValue(1, 1, 1, 1, 0, 0, 0, 0), "normal", new RectangleValue(0, 0, 6, 3), false),
            environment.Records[0]);
        Assert.Equal(new DrawCall(clipped.Id, source.Id, new MatrixValue(3, 0, 0, 3, 0, 0), null, null, new RectangleValue(2, 1, 3, 1), false),
            environment.Records[1]);
    }

    public static TheoryData<Matrix?, ColorTransform?, string?, Rectangle?, bool> 対象外のdraw引数 => new()
    {
        { new Matrix(1, 0.1, 0, 1), null, null, null, false },
        { null, new ColorTransform(0.5), null, null, false },
        { null, null, "add", null, false },
        { null, null, null, null, true },
    };

    [Theory]
    [MemberData(nameof(対象外のdraw引数))]
    public void 対象外のdraw引数は明示的に失敗し描画も記録もしない(Matrix? matrix, ColorTransform? colorTransform, string? blendMode, Rectangle? clipRect, bool smoothing)
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 1, 1, 0xFF102030);
        var target = new BitmapData(environment, 2, 2, true, 0);
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, matrix, colorTransform, blendMode, clipRect, smoothing));
        Assert.Equal(new uint[2], Row(target, 0));
        Assert.Empty(environment.Records);
    }

    [Fact]
    public void 同じ画像へのdrawは明示的に失敗する()
    {
        var self = new BitmapData(new FlashEnvironment(), 1, 1, true, 0);
        Assert.Throws<AsNotImplementedException>(() => self.draw(self));
    }

    // AS3 の draw の第 1 仮引数は IBitmapDrawable（ActionScript 3.0 Reference の BitmapData.draw。BitmapData と DisplayObject が実装する）。
    // stage.quality が low でないときの DisplayObject の描画（Godot での起動の設計 §4.4）は未実装で、AS3 の Error にしない（引数の型の変換の TypeError #1034 になると、原作の catch(err:Error) が
    // 受けて、未実装がゲームのエラー表示に化ける。原作 TitleScreen.as:2740 `this.Main.temp_img.draw(this)` → :698 の catch）。
    // 動的な呼出し（AsOps.Call）・型付きの呼出し（生成物は、代入できる型をそのまま、`*` を AsOps.Coerce<IBitmapDrawable> で渡す）の
    // どちらも同じ。
    [Fact]
    public void stageのqualityがlowでないDisplayObjectを元にしたdrawは未実装でAS3のErrorにならない()
    {
        var environment = new FlashEnvironment();
        var target = new BitmapData(environment, 2, 2, true, 0);
        var sprite = new Sprite(environment);
        foreach (var call in new Action[]
        {
            () => AsOps.Call(target, "draw", sprite),
            () => target.draw(sprite),
            () => target.draw(AsOps.Coerce<IBitmapDrawable>((object)sprite)),
        })
        {
            var failure = Assert.Throws<AsNotImplementedException>(call);
            Assert.False(AsError.TryWrap(failure, out _));
        }
        Assert.Equal(new uint[2], Row(target, 0));
        Assert.Empty(environment.Records);
    }

    // IBitmapDrawable でない値は、仮引数の型への変換で TypeError #1034（AS3 の呼出しの引数の coerce。設計 §4.3「宣言型への格納」）。
    // BitmapData は、動的な呼出しでも描ける。
    [Fact]
    public void IBitmapDrawableでない値を元にしたdrawはTypeErrorでBitmapDataは動的な呼出しでも描ける()
    {
        var environment = new FlashEnvironment();
        var target = new BitmapData(environment, 1, 1, true, 0);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Call(target, "draw", 5d)).errorID);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Call(target, "draw", "x")).errorID);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Call(target, "draw", new Point())).errorID);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => target.draw(AsOps.Coerce<IBitmapDrawable>((object)5d))).errorID);
        Assert.Equal("IBitmapDrawable", AsClass.Of<IBitmapDrawable>().Name);
        Assert.Empty(environment.Records);
        AsOps.Call(target, "draw", Pixels(environment, 1, 1, 0xFF102030));
        Assert.Equal(0xFF102030u, target.ReadStored(0, 0));
        Assert.Single(environment.Records);
    }

    // null の source: ActionScript 3.0 Reference は ArgumentError（「The source is null or not a valid IBitmapDrawable object」）、
    // Ruffle f442d833 は TypeError #2007（core/src/avm2/globals/flash/display/bitmap_data.rs:948 の get_object）。食い違うので未実装。
    [Fact]
    public void nullを元にしたdrawは未実装()
    {
        var environment = new FlashEnvironment();
        var target = new BitmapData(environment, 1, 1, true, 0);
        Assert.False(AsError.TryWrap(Assert.Throws<AsNotImplementedException>(() => target.draw(null!)), out _));
        Assert.False(AsError.TryWrap(Assert.Throws<AsNotImplementedException>(() => AsOps.Call(target, "draw", (object?)null)), out _));
        Assert.False(AsError.TryWrap(Assert.Throws<AsNotImplementedException>(() => AsOps.Call(target, "draw", AsUndefined.Value)), out _));
        Assert.Empty(environment.Records);
    }

    [Fact]
    public void 窓四隅のα零と閉じるボタンのα155は不透明の親画像で背景へ合成される()
    {
        var environment = new FlashEnvironment();
        var parent = new BitmapData(environment, 8, 4, false, 0);
        parent.fillRect(parent.rect, 0xFF204060);
        // 窓: 生画像（四隅α=0・本体α=255）を3倍化した透明画像を、不透明の親へ3引数copyPixels。
        var dialog = Pixels(environment, 2, 1, 0x00000000, 0xFFF0E0D0);
        var windowImage = new BitmapData(environment, 6, 3, true, 0);
        var three = new Matrix();
        three.scale(3, 3);
        windowImage.draw(dialog, three, new ColorTransform(), BlendMode.NORMAL, new Rectangle(0, 0, 6, 3), false);
        Assert.Equal((0u, 0xF0E0D0u), (windowImage.getPixel(0, 0), windowImage.getPixel(5, 2)));
        parent.copyPixels(windowImage, new Rectangle(0, 0, 6, 3), new Point(1, 1));
        Assert.Equal(new[] { 0xFF204060u, 0xFF204060, 0xFF204060, 0xFF204060, 0xFFF0E0D0, 0xFFF0E0D0, 0xFFF0E0D0, 0xFF204060 }, Row(parent, 1));
        // ×: SWF格納値 α=155・113 の画素を3倍化した effect から、不透明の親へ3引数copyPixels。
        var effectSymbol = Pixels(environment, 1, 1, 0x9B717171);
        var effect = new BitmapData(environment, 3, 3, true, 0);
        effect.draw(effectSymbol, three, new ColorTransform(), BlendMode.NORMAL, new Rectangle(0, 0, 3, 3), false);
        parent.copyPixels(effect, new Rectangle(0, 0, 1, 1), new Point(0, 3));
        Assert.Equal(0xFF7D8A96u, parent.ReadStored(0, 3));
        Assert.Equal(0xFF204060u, parent.ReadStored(1, 3));
    }

    [Fact]
    public void 指紋は寸法と透過と格納値列のSHA256()
    {
        var environment = new FlashEnvironment();
        Assert.Equal("9ac1a7f02ee20f393248402580cacce8c810203479a712a63c1fda326314056e", Pixels(environment, 2, 1, 0, 0x9B717171).Fingerprint());
        Assert.Equal("e97fcc4860cf7ad76e8242a70292f5942ea080a48a35b675de2e1aca40937ab6", new BitmapData(environment, 2, 1, false, 0).Fingerprint());
    }

    // ---- 段1 Task 3 で足したメンバー。期待値は ActionScript 3.0 Reference と Ruffle f442d833 core/src/bitmap/operations.rs の規則から手で作った。

    // operations.rs:93-103 get_pixel32: 範囲外は 0。不透明画像は α=255 と色。透過画像は非乗算の ARGB（α=0 は 0、α=255 は色そのまま）。
    [Fact]
    public void getPixel32はARGBを返し範囲外は零で中間αの読戻しは対象外として失敗する()
    {
        var environment = new FlashEnvironment();
        var bitmap = Pixels(environment, 3, 1, 0x00000000, 0xFFF0E0D0, 0x9B717171);
        Assert.Equal(0u, bitmap.getPixel32(0, 0));
        Assert.Equal(0xFFF0E0D0u, bitmap.getPixel32(1, 0));
        Assert.Equal(0u, bitmap.getPixel32(-1, 0));
        Assert.Equal(0u, bitmap.getPixel32(3, 0));
        Assert.Equal(0u, bitmap.getPixel32(0, 1));
        Assert.Throws<AsNotImplementedException>(() => bitmap.getPixel32(2, 0));
        Assert.Equal(0xFF123456u, new BitmapData(environment, 1, 1, false, 0x00123456).getPixel32(0, 0));
    }

    // operations.rs:105-127 set_pixel: RGB を書き、画素のαを保つ。透過画像は今のαで乗算して格納する（α=0 は 0 のまま）。
    // 不透明画像は α=255。範囲外（負の座標を含む）は何もしない。
    [Fact]
    public void setPixelはRGBを書いて画素のαを保ち範囲外は何もしない()
    {
        var environment = new FlashEnvironment();
        var opaque = new BitmapData(environment, 2, 1, false, 0);
        opaque.setPixel(1, 0, 0x80123456);     // 色のαの部分は見ない
        Assert.Equal(new[] { 0xFF000000u, 0xFF123456u }, Row(opaque, 0));

        var transparent = Pixels(environment, 3, 1, 0x00000000, 0xFF000000, 0x9B717171);
        transparent.setPixel(0, 0, 0xFFFFFF);  // α=0 の画素は、乗算すると 0
        transparent.setPixel(1, 0, 0xABCDEF);  // α=255 の画素は色そのまま
        Assert.Equal(new[] { 0x00000000u, 0xFFABCDEFu, 0x9B717171u }, Row(transparent, 0));
        transparent.setPixel(2, 0, 0x112233);  // 中間αの画素は今のαで乗算する（Ruffle to_premultiplied_alpha。設計 §4.4）
        transparent.setPixel(-1, 0, 0x111111);
        transparent.setPixel(3, 0, 0x111111);
        transparent.setPixel(0, 1, 0x111111);
        Assert.Equal(new[] { 0x00000000u, 0xFFABCDEFu, 0x9B0A151Fu }, Row(transparent, 0));
        Assert.Empty(environment.Records);
    }

    // operations.rs:139-185 flood_fill: 始点と同じ格納値で上下左右につながる領域だけを塗る。斜めはつながらない。
    [Fact]
    public void floodFillは同じ格納値でつながる領域を塗る()
    {
        var environment = new FlashEnvironment();
        var bitmap = new BitmapData(environment, 3, 3, false, 0x000000);
        // . # .
        // # . .
        // . . .
        bitmap.setPixel(1, 0, 0xFFFFFF);
        bitmap.setPixel(0, 1, 0xFFFFFF);
        bitmap.floodFill(2, 2, 0x0000FF);
        const uint K = 0xFF000000, W = 0xFFFFFFFF, B = 0xFF0000FF;
        Assert.Equal(new[] { K, W, B }, Row(bitmap, 0));   // 左上は斜めにしか接していないので残る
        Assert.Equal(new[] { W, B, B }, Row(bitmap, 1));
        Assert.Equal(new[] { B, B, B }, Row(bitmap, 2));
        // 始点が塗り色と同じ・範囲外なら何もしない。
        string before = bitmap.Fingerprint();
        bitmap.floodFill(2, 2, 0x0000FF);
        bitmap.floodFill(3, 0, 0x00FF00);
        bitmap.floodFill(0, -1, 0x00FF00);
        Assert.Equal(before, bitmap.Fingerprint());
        // 透過画像は色を乗算して格納する（α=0 は 0）。
        var transparent = new BitmapData(environment, 2, 1, true, 0xFF102030);
        transparent.floodFill(0, 0, 0x00FFFFFF);
        Assert.Equal(new[] { 0u, 0u }, Row(transparent, 0));
        transparent.floodFill(0, 0, 0x80FFFFFF);
        Assert.Equal(new[] { 0x80808080u, 0x80808080u }, Row(transparent, 0));
    }

    // ActionScript 3.0 Reference の lock・unlock: 表示の更新を遅らせるだけで、画素の読み書きには影響しない。
    [Fact]
    public void lockとunlockは画素の読み書きを変えない()
    {
        var environment = new FlashEnvironment();
        var bitmap = new BitmapData(environment, 1, 1, false, 0);
        bitmap.@lock();
        bitmap.setPixel(0, 0, 0x123456);
        Assert.Equal(0x123456u, bitmap.getPixel(0, 0));
        bitmap.unlock();
        bitmap.unlock(new Rectangle(0, 0, 1, 1));
        Assert.Equal(0x123456u, bitmap.getPixel(0, 0));
        // 動的な受け手からも同じメンバー（原作の `x.setPixel(…)` 10 件・`x.getPixel(…)` 40 件）。
        AsOps.Call(bitmap, "lock");
        AsOps.Call(bitmap, "setPixel", 0, 0, 0x654321);
        Assert.Equal((double)0x654321, AsOps.Call(bitmap, "getPixel", 0, 0));
    }

    // ---- merge（plan「真エンディング」Task 1。設計 §4.4 の merge の行）。期待値は Ruffle f442d833 operations.rs:958-1043 の式（各成分
    // (元 × 乗数 + 先 × (256 − 乗数)) ÷ 256 の切り捨て、先の透過で格納）の手計算。色は任意の値。

    private static void MergeAll(BitmapData target, BitmapData source, Rectangle sourceRect, Point destPoint, uint multiplier) =>
        target.merge(source, sourceRect, destPoint, multiplier, multiplier, multiplier, multiplier);

    [Fact]
    public void mergeは不透明どうしの各成分を乗数で混ぜて256で割り切り捨てる()
    {
        var environment = new FlashEnvironment();
        var target = new BitmapData(environment, 3, 3, false, 0xAABBCCDD);
        var source = new BitmapData(environment, 3, 3, false, 0x12345678);
        // R (0x34 × 32 + 0xBB × 224) ÷ 256 = 170.125、G (0x56 × 64 + 0xCC × 192) ÷ 256 = 174.5、B (0x78 × 128 + 0xDD × 128) ÷ 256 = 170.5
        // → 0xAA・0xAE・0xAA（Ruffle のテスト avm1/bitmap_data_thorough/merge の Flash の出力の不透明どうしと同じ。G は四捨五入なら 0xAF）。
        target.merge(source, new Rectangle(0, 0, 2, 2), new Point(1, 1), 32, 64, 128, 256);
        const uint D = 0xFFBBCCDD, M = 0xFFAAAEAA;
        Assert.Equal(new[] { D, D, D }, Row(target, 0));
        Assert.Equal(new[] { D, M, M }, Row(target, 1));
        Assert.Equal(new[] { D, M, M }, Row(target, 2));
        // R (57 × 10 + 187 × 246) ÷ 256 = 181.92 → 181（0xB5。偶数丸め・四捨五入なら 0xB6）。
        var red = new BitmapData(environment, 1, 1, false, 0xBB0000);
        MergeAll(red, new BitmapData(environment, 1, 1, false, 0x390000), new Rectangle(0, 0, 1, 1), new Point(), 10);
        Assert.Equal(0xFFB50000u, red.ReadStored(0, 0));
        Assert.Empty(environment.Records);
    }

    [Fact]
    public void mergeの乗数はint32へ読んで0から256へ切り詰め成分ごとに独立()
    {
        var environment = new FlashEnvironment();
        uint Opaque(uint r, uint g, uint b, uint a)
        {
            var target = new BitmapData(environment, 1, 1, false, 0x102030);
            target.merge(new BitmapData(environment, 1, 1, false, 0xF0E0D0), new Rectangle(0, 0, 1, 1), new Point(), r, g, b, a);
            return target.ReadStored(0, 0);
        }
        Assert.Equal(0xFF102030u, Opaque(0, 0, 0, 0));                  // 0 は先のまま
        Assert.Equal(0xFFF0E0D0u, Opaque(256, 256, 256, 0));            // 256 は元の値。不透明な先の α は α の乗数によらず 255
        Assert.Equal(0xFFF0E0D0u, Opaque(300, 0x7FFFFFFF, 1000, 256));  // 256 を超える値は 256
        // uint の 2^31 以上は負の int（Ruffle の get_i32）で 0 と同じ（AVM1 の Flash の出力でも −1・−2 は 0 と同じ）。
        Assert.Equal(0xFF102030u, Opaque(0x80000000, 0xFFFFFFFF, 0xFFFFFFFE, 0x80000000));
        // 成分ごとに独立: R 0 → 0x10、G (0xE0 × 128 + 0x20 × 128) ÷ 256 = 0x80、B 256 → 0xD0。
        Assert.Equal(0xFF1080D0u, Opaque(0, 128, 256, 0));
        // 透過の先は α も同じ式: α 0 の先へ α 255 の元を混ぜると、α の乗数 0 なら α 0（格納値 0）、256 なら α 255。
        uint Transparent(uint r, uint g, uint b, uint a)
        {
            var target = Pixels(environment, 1, 1, 0x00000000);
            target.merge(Pixels(environment, 1, 1, 0xFFF0E0D0), new Rectangle(0, 0, 1, 1), new Point(), r, g, b, a);
            return target.ReadStored(0, 0);
        }
        Assert.Equal(0u, Transparent(256, 256, 256, 0));
        Assert.Equal(0xFFF0E0D0u, Transparent(256, 256, 256, 256));
        Assert.Equal(0xFF0070D0u, Transparent(0, 128, 256, 256));       // G (0xE0 × 128 + 0 × 128) ÷ 256 = 0x70
    }

    [Fact]
    public void mergeの矩形は偶数丸めで置き場所はToInt32で範囲は先と元の全体の交わり()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 3, 1, 0xFF0000AA, 0xFF0000BB, 0xFF0000CC);
        uint[] Merged(Rectangle sourceRect, Point destPoint)
        {
            var target = new BitmapData(environment, 3, 1, false, 0);
            MergeAll(target, source, sourceRect, destPoint, 256);  // 乗数 256 は元の値（α 255 の元なら複写と同じ）
            return Row(target, 0);
        }
        const uint K = 0xFF000000;
        // 元の外へ出る矩形と、左が切れる置き場所: 元 [2] → 先 [0] だけ。
        Assert.Equal(new[] { 0xFF0000CCu, K, K }, Merged(new Rectangle(1, 0, 5, 1), new Point(-1, 0)));
        // 小数の置き場所は 0 の方へ切り捨て: (1.7, −0.5) → (1, 0)。
        Assert.Equal(new[] { K, 0xFF0000AAu, 0xFF0000BB }, Merged(new Rectangle(0, 0, 2, 1), new Point(1.7, -0.5)));
        // 矩形は x = round(0.5) = 0、x + width = round(1.5) = 2 の 2 画素。
        Assert.Equal(new[] { K, 0xFF0000AAu, 0xFF0000BB }, Merged(new Rectangle(0.5, 0, 1, 1), new Point(1, 0)));
        // 外の置き場所と幅 0 の矩形は何もしない（Flash の出力でも先のまま）。
        Assert.Equal(new[] { K, K, K }, Merged(source.rect, new Point(100, 100)));
        Assert.Equal(new[] { K, K, K }, Merged(new Rectangle(1, 0, 0, 1), new Point()));
        // 左上が切れる置き場所 (−1, −1): 元 (1, 1) → 先 (0, 0) だけ。
        var grid = Pixels(environment, 2, 2, 0xFF000011, 0xFF000022, 0xFF000033, 0xFF000044);
        var corner = new BitmapData(environment, 2, 2, false, 0);
        MergeAll(corner, grid, grid.rect, new Point(-1, -1), 256);
        Assert.Equal(new[] { 0xFF000044u, K }, Row(corner, 0));
        Assert.Equal(new[] { K, K }, Row(corner, 1));
    }

    // 原作 EndingImage.as:1365 の形（同じ透過画像の中で、重ならない矩形から矩形へ。毎フレーム累積する）。
    [Fact]
    public void mergeは同じ透過画像の重ならない矩形を書く前の画素で混ぜ切り捨てで累積する()
    {
        var environment = new FlashEnvironment();
        // [0]・[1] が元、[2]・[3] が先。α 0 どうしは 0 のまま、α 255 どうしは (0xF0 × 128 + 0x10 × 128) ÷ 256 = 0x80。
        var bitmap = Pixels(environment, 4, 1, 0x00000000, 0xFFF0F0F0, 0x00000000, 0xFF101010);
        MergeAll(bitmap, bitmap, new Rectangle(0, 0, 2, 1), new Point(2, 0), 128);
        Assert.Equal(new[] { 0u, 0xFFF0F0F0, 0u, 0xFF808080 }, Row(bitmap, 0));
        // 乗数 3, 6, …, 255 の 85 回と 255 の 4 回: 先は元 − 1（0xEF）で止まる（(0xF0 × 255 + 0xEF × 1) ÷ 256 = 239.996 の切り捨て）。
        var fading = Pixels(environment, 4, 1, 0x00000000, 0xFFF0F0F0, 0x00000000, 0xFF101010);
        for (int count = 1; count <= 89; count++)
            MergeAll(fading, fading, new Rectangle(0, 0, 2, 1), new Point(2, 0), (uint)Math.Min(count * 3, 255));
        Assert.Equal(new[] { 0u, 0xFFF0F0F0, 0u, 0xFFEFEFEF }, Row(fading, 0));
        // α 255 の元と α 0 の先を乗数 128 で混ぜると、α (255 × 128) ÷ 256 = 127、色 (0xF0 × 128) ÷ 256 = 120 を先の透過で格納する
        // （(120 × 127 + 127) ÷ 255 = 60。設計 §4.4 の中間αの格納）。
        var half = Pixels(environment, 2, 1, 0xFFF0F0F0, 0x00000000);
        MergeAll(half, half, new Rectangle(0, 0, 1, 1), new Point(1, 0), 128);
        Assert.Equal(new[] { 0xFFF0F0F0u, 0x7F3C3C3Cu }, Row(half, 0));
        // その中間αの画素を読む merge は止まる（読戻しの印）。
        Assert.Throws<AsNotImplementedException>(() => MergeAll(half, half, new Rectangle(0, 0, 1, 1), new Point(1, 0), 128));
        Assert.Equal(new[] { 0xFFF0F0F0u, 0x7F3C3C3Cu }, Row(half, 0));
        Assert.Empty(environment.Records);
    }

    [Fact]
    public void 対象外のmergeの形は明示的に失敗し画素も記録も変えない()
    {
        var environment = new FlashEnvironment();
        var other = new FlashEnvironment();
        void Stops(BitmapData target, Action merge)
        {
            string before = target.Fingerprint();
            Assert.Throws<AsNotImplementedException>(merge);
            Assert.Equal(before, target.Fingerprint());
        }
        // 交わりの中の元の中間α（[0] は読める画素でも、書く前に止まる）。
        var opaque = new BitmapData(environment, 2, 1, false, 0x102030);
        var middleSource = Pixels(environment, 2, 1, 0xFF000000, 0x80404040);
        Stops(opaque, () => MergeAll(opaque, middleSource, middleSource.rect, new Point(), 128));
        // 交わりの中の先の中間α。
        var middleTarget = Pixels(environment, 2, 1, 0xFF000000, 0x80404040);
        Stops(middleTarget, () => MergeAll(middleTarget, new BitmapData(environment, 2, 1, false, 0), new Rectangle(0, 0, 2, 1), new Point(), 128));
        // 同じ画像で、元と先の範囲が重なる（同じ置き場所も）。
        var same = Pixels(environment, 3, 1, 0xFF0000AA, 0xFF0000BB, 0xFF0000CC);
        Stops(same, () => MergeAll(same, same, new Rectangle(0, 0, 2, 1), new Point(1, 0), 128));
        Stops(same, () => MergeAll(same, same, same.rect, new Point(), 128));
        // 別の環境の元。
        Stops(opaque, () => MergeAll(opaque, Pixels(other, 1, 1, 0xFF102030), new Rectangle(0, 0, 1, 1), new Point(), 128));
        // 非有限・int32 の範囲外の矩形の値。
        var small = new BitmapData(environment, 1, 1, false, 0);
        Stops(opaque, () => MergeAll(opaque, small, new Rectangle(double.NaN, 0, 1, 1), new Point(), 128));
        Stops(opaque, () => MergeAll(opaque, small, new Rectangle(0, 0, double.PositiveInfinity, 1), new Point(), 128));
        Assert.Empty(environment.Records);
        Assert.Empty(other.Records);

        // 交わりの外の中間αでは止めない（元の [1]・先の [1] は読まない）。
        middleSource.merge(new BitmapData(environment, 1, 1, false, 0x0000FF), new Rectangle(0, 0, 1, 1), new Point(), 256, 256, 256, 256);
        Assert.Equal(new[] { 0xFF0000FFu, 0x80404040 }, Row(middleSource, 0));
        MergeAll(opaque, middleSource, new Rectangle(0, 0, 1, 1), new Point(1, 0), 256);
        Assert.Equal(new[] { 0xFF102030u, 0xFF0000FF }, Row(opaque, 0));
    }
}
