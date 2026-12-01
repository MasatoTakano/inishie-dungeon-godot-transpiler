using As3Transpiler.Probe;
using As3Transpiler.Runtime;
using Xunit;
using static As3Transpiler.Tests.WindowProbeFixture;

namespace As3Transpiler.Tests;

// 経路調査§3.3（画像・参照）と W11 の描画処理を、検証ホストと fresh に生成した生成物（WindowProbeFixture）の実接続で検証する。
// 画素と指紋は tests 外の一時 Python（原作 WindowBase.as:45-75,156-284 の手順と経路調査§4.2 の式の別実装）で計算した。
// 合成素材の背景は位置で色が変わる（(40+2x, 3y, 200−x)）ので、wallBox が拡大済み背景のどの画素を読んだかが色に現れる。
[Collection(FrontendCollection.Name)]
public sealed class WindowProbeDrawingTests
{
    private const string TitleWindowFingerprint = "b7de5ad7aa41568f848c3f7c293b3b8f02b6a68c7b985207924d6418adca7f41";
    private const string TitleHeadFingerprint = "bfe0f4be9b141a922302af692480d9db6b4aaaac74f1c0c0d62ca0a3951e2f6e";
    private const string RenamedWindowFingerprint = "e4304cc71774ea9818c08d6f9fbc302f081216608ac3ec75784ad36fcc7b2703";

    [Fact]
    public void 窓と閉じるボタンは共有の親imgへ窓から順に描き四隅のα零は背景を残しα155は合成する()
    {
        var probe = NewProbe();
        var (window, last) = OpenStatic(probe);
        var button = Button(window);
        var img = probe.Parent.img;
        // 窓とボタンは親の同じ img を参照し（WindowBase.as:65・CloseButton.as:21）、片方の描画が別コピーへ逃げない。
        Assert.Same(img, Get(window, "img"));
        Assert.Same(img, button.img);
        var draws = last.Records.OfType<CopyPixelsCall>().ToArray();
        Assert.Equal(new[] { (img.Id, WindowImage(window).Id), (img.Id, probe.Parent.Main.imgs.effect.Id) }, draws.Select(d => (d.Target, d.Source)));
        Assert.Equal(StaticNormalScreenFingerprint, img.Fingerprint());
        foreach (var (x, y, expected) in new[]
        {
            (90, 60, 0xFF204060u),    // 窓の左上（原画 α=0）: 3引数 copyPixels で不透明先へ合成され、背景色のまま
            (389, 299, 0xFF204060u),  // 窓の右下（原画 α=0）
            (93, 63, 0xFF2A03C7u),    // 窓（原画 (1,1) = (42,3,199)）
            (351, 69, 0xFFD60971u),   // ×の左上（原画 α=0）: 窓の画素 (214,9,113) が残る
            (354, 69, 0xFF306090u),   // ×（通常絵）
            (363, 81, 0xFFC8799Cu),   // ×の α=155（格納 0x71）を窓の画素 (222,21,109) へ blend_over: 113+((222*101)>>8)=200 等
            (378, 96, 0xFFE82468u),   // ×の外（窓）
        })
            Assert.Equal(expected, img.ReadStored(x, y));
    }

    [Fact]
    public void タイトルありの窓はヘッダを保存し枠を描いてから文字を重ね配置は原作の式どおり()
    {
        var probe = NewProbe(title: "メニュー");
        probe.RequestWindow();
        var created = probe.RunFrame();
        var window = View(probe.Window!);
        var windowImage = WindowImage(window);
        var head = window.tmp_head!;
        var frameHead = Head(probe, 1, 0, 0, false).ToArray();
        Assert.Equal(frameHead, created.Records.Take(frameHead.Length));
        var part = created.Records.Skip(frameHead.Length).TakeWhile(r => r is not WindowCreated).ToArray();

        // WindowBase.as:53-63: draw → tmp_head へ (0,12,300,33) → TextBmp("メニュー",0) → wallBox の塗り286回 → 枠の複写 → 文字の複写。
        Assert.Equal(291, part.Length);
        Assert.IsType<DrawCall>(part[0]);
        Assert.Equal(new CopyPixelsCall(head.Id, windowImage.Id, new RectangleValue(0, 12, 300, 33), new PointValue(0, 0), null, null, false), part[1]);
        var text = Assert.IsType<TextBmpCalled>(part[2]);
        Assert.Equal(("メニュー", 0), (text.Text, text.Style));
        // wallBox(new Rectangle(117,15,66,27)): 66=int(31/3)*3+36、117=int((300−66)/2/3)*3。塗りは int(66/3)=22 列 × int(27/3+1)=10 行の内側、
        // 下22・右10・上22・左10、角2（計286）。内側 (0,0) は getPixel(117,15)=(118,15,161) を drawOverlay(…,0x202020) → (29,3,40)。
        var fills = part[3..289].Cast<FillRectCall>().ToArray();
        int box = fills[0].Target;
        Assert.All(fills, f => Assert.Equal(box, f.Target));
        Assert.Equal(new FillRectCall(box, new RectangleValue(3, 3, 3, 3), 0x001D0328), fills[0]);
        // 角は getPixel の値をそのまま: 右上 getPixel(183,12)=(162,12,139)、左下 getPixel(114,42)=(116,42,162)。
        Assert.Equal(new FillRectCall(box, new RectangleValue(69, 0, 3, 3), 0x00A20C8B), fills[^2]);
        Assert.Equal(new FillRectCall(box, new RectangleValue(0, 30, 3, 3), 0x00742AA2), fills[^1]);
        // 枠画像（不透明 72×33）を (117−3, 15−3) へ。文字は x=(300−31)/2=134.5（Number のまま渡し copyPixels が ToInt32 で 134）・y=20、
        // alpha 画像＝自身・alphaPoint (0,0)・mergeAlpha=true。
        Assert.Equal(new CopyPixelsCall(windowImage.Id, box, new RectangleValue(0, 0, 72, 33), new PointValue(114, 12), null, null, false), part[289]);
        Assert.Equal(new CopyPixelsCall(windowImage.Id, text.Result, new RectangleValue(0, 0, 31, 20), new PointValue(134.5, 20), text.Result,
            new PointValue(0, 0), true), part[290]);

        Assert.Equal((300, 33, false, 0xFF280CC8u), (head.width, head.height, head.Transparent, head.ReadStored(0, 0)));
        Assert.Equal(TitleHeadFingerprint, head.Fingerprint());
        Assert.Equal(TitleWindowFingerprint, windowImage.Fingerprint());
        foreach (var (x, y, expected) in new[]
        {
            (117, 15, 0xFF1D0328u),   // 内側: drawOverlay(getPixel(117,15), 0x202020)
            (120, 15, 0xFF1E0328u),   // 内側の次の列: getPixel(120,15)=(120,15,160)
            (117, 42, 0xFF9E68BCu),   // 下: drawOverlay(getPixel(117,42), 0xA5A5A5)（内側の最終行を上書き）
            (183, 15, 0xFFBD55ADu),   // 右: drawOverlay(getPixel(183,15), 0xA5A5A5)
            (117, 12, 0xFF580979u),   // 上: drawOverlay(getPixel(117,12), 0x606060)
            (114, 15, 0xFF570B79u),   // 左: drawOverlay(getPixel(114,15), 0x606060)
            (183, 12, 0xFFA20C8Bu),   // 右上の角
            (114, 42, 0xFF742AA2u),   // 左下の角
            (113, 20, 0xFF7212A3u),   // 枠の外は拡大済み背景のまま
            (186, 20, 0xFFA4128Au),
            (114, 45, 0xFF742DA2u),
            (135, 22, 0xFFF0E0D0u),   // 文字（α=255）
            (134, 20, 0xFF863E2Eu),   // 文字の (0,0)（α=155）を枠の内側へ blend_over
            (164, 20, 0xFF250424u),   // 文字の α=0 は枠の内側が残る
        })
            Assert.Equal(expected, windowImage.ReadStored(x, y));
    }

    [Fact]
    public void titleNameSetはヘッダを戻してから三ピクセル右へ枠を描き直して文字を重ねる()
    {
        var probe = NewProbe(title: "メニュー");
        probe.RequestWindow();
        probe.RunFrame();
        var window = View(probe.Window!);
        var windowImage = WindowImage(window);
        var head = window.tmp_head!;
        Call(window, "titleNameSet", "別名");
        var records = probe.Environment.TakeRecords();

        // WindowBase.as:158-164: ヘッダを (0,12) へ戻す → TextBmp → wallBox(new Rectangle(117+3,15,66,27)) → 枠を (117,12) へ → 文字。
        Assert.Equal(290, records.Count);
        Assert.Equal(new CopyPixelsCall(windowImage.Id, head.Id, new RectangleValue(0, 0, 300, 33), new PointValue(0, 12), null, null, false), records[0]);
        var text = Assert.IsType<TextBmpCalled>(records[1]);
        Assert.Equal(("別名", 0), (text.Text, text.Style));
        var fills = records.Skip(2).Take(286).Cast<FillRectCall>().ToArray();
        int box = fills[0].Target;
        Assert.All(fills, f => Assert.Equal(box, f.Target));
        Assert.Equal(new CopyPixelsCall(windowImage.Id, box, new RectangleValue(0, 0, 72, 33), new PointValue(117, 12), null, null, false), records[288]);
        Assert.Equal(new CopyPixelsCall(windowImage.Id, text.Result, new RectangleValue(0, 0, 31, 20), new PointValue(134.5, 20), text.Result,
            new PointValue(0, 0), true), records[289]);
        Assert.Equal("別名", Get(window, "title_name"));
        Assert.Equal(RenamedWindowFingerprint, windowImage.Fingerprint());
        foreach (var (x, y, expected) in new[]
        {
            (114, 20, 0xFF7412A2u),   // 旧枠の左列はヘッダの復元で拡大済み背景へ戻る
            (120, 15, 0xFF1E0328u),   // 新しい内側 (0,0): drawOverlay(getPixel(120,15), 0x202020)
            (186, 15, 0xFFBE55ACu),   // 新しい右列
            (186, 12, 0xFFA40C8Au),   // 新しい右上の角
            (117, 42, 0xFF762AA1u),   // 新しい左下の角
            (135, 22, 0xFFF0E0D0u),
        })
            Assert.Equal(expected, windowImage.ReadStored(x, y));
    }

    [Fact]
    public void lineBoxは上と左と右と下の順に窓画像を四回塗る()
    {
        var probe = NewProbe();
        probe.RequestWindow();
        probe.RunFrame();
        var window = View(probe.Window!);
        var windowImage = WindowImage(window);
        // 3クラス内では呼ばれない関数（唯一の呼出し元 CreateWindow.as:76-103 の色は 0xFF000000）。生成した関数を直接呼ぶ。
        Call(window, "lineBox", new Rectangle(10, 20, 30, 12), 0xFF123456u);
        Assert.Equal(new FlashRecord[]
        {
            new FillRectCall(windowImage.Id, new RectangleValue(10, 20, 30, 3), 0xFF123456),
            new FillRectCall(windowImage.Id, new RectangleValue(10, 23, 3, 9), 0xFF123456),
            new FillRectCall(windowImage.Id, new RectangleValue(37, 23, 3, 9), 0xFF123456),
            new FillRectCall(windowImage.Id, new RectangleValue(13, 29, 24, 3), 0xFF123456),
        }, probe.Environment.TakeRecords());
        foreach (var (x, y) in new[] { (10, 20), (39, 22), (10, 31), (39, 31), (13, 29), (36, 31) })
            Assert.Equal(0xFF123456u, windowImage.ReadStored(x, y));
        // 枠の内側と外側は拡大済み背景のまま: (13,23)→原画(4,7)=(48,21,196)、(12,32)→(4,10)、(40,20)→(13,6)。
        Assert.Equal((0xFF3015C4u, 0xFF301EC4u, 0xFF4212BBu), (windowImage.ReadStored(13, 23), windowImage.ReadStored(12, 32), windowImage.ReadStored(40, 20)));
    }

    // drawOverlay（WindowBase.as:236-284）: 第2色の各成分が 129 より大なら −255+2(b+a)−b*a/127.5、127 未満なら b/127.5*a、127..129 なら
    // 第1色の成分。各成分と結果は uint へ格納（零方向の切捨て）。第1色の上位 8bit は `>>> 16 & 0xFF` で落ちる。
    [Theory]
    [InlineData(0x808080u, 0x202020u, 0x202020u)]     // 経路調査§3.3 の例: uint(32/127.5*128)=32
    [InlineData(0xFFC84080u, 0x7E7F81u, 0xC54080u)]   // 126: uint(126/127.5*200)=197、127: 0x40、129: 0x80
    [InlineData(0x40C850u, 0x82827Fu, 0x43C950u)]     // 130: uint(−255+2*(130+64)−130*64/127.5)=67、130: 201、127: 0x50
    [InlineData(0x000000u, 0x828282u, 0x050505u)]     // 130 と第1色0: −255+260=5
    [InlineData(0xFFFFFFu, 0x7E7E7Eu, 0xFCFCFCu)]     // 126 と第1色255: 126/127.5*255=252
    public void drawOverlayは第二色の成分126と127と129と130で分岐しuintへ格納する(uint first, uint second, uint expected)
    {
        var probe = NewProbe();
        probe.RequestWindow();
        probe.RunFrame();
        Assert.Equal(expected, Call(probe.Window!, "drawOverlay", first, second));
    }
}
