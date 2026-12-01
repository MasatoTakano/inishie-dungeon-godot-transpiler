using As3Transpiler.Probe;
using As3Transpiler.Runtime;
using Xunit;
using static As3Transpiler.Tests.WindowProbeFixture;

namespace As3Transpiler.Tests;

// 共通検証ホスト（WindowProbe）と、原作の Effect・CloseButton・WindowBase を fresh に生成した生成物（WindowProbeFixture）の実接続で、
// 経路調査§3.1〜§3.2 の有限ケースと所有者契約（W09/W10）を検証する。親は動的な値として渡る（生成物は名前でメンバーを解決する）。
// 所有者の1フレームは PlayScreen.mainFunc の1反復の順（:1289-1292 → :1643-1647 → :2148-2169・menuFrame :2236-2249 → :2196-2199
// → :2212-2220）。窓の閉鎖・参照解除はホストが生成コードの戻り値だけで行い、テストはクリック成立や閉鎖完了を補わない。
[Collection(FrontendCollection.Name)]
public sealed class WindowProbeTests
{
    [Fact]
    public void 素材は非乗算RGBAから天井の式で格納値へ戻す()
    {
        var image = new StraightRgbaImage(3, 1, new byte[] { 185, 185, 185, 155, 10, 20, 30, 0, 12, 34, 56, 255 });
        // ceil(185*155/255)=113（0x71）。setPixel32 と同じ (p*a+127)/255 なら 112 になる（経路調査§3.3）。α=0 は色を失い、α=255 はそのまま。
        Assert.Equal(new[] { 0x9B717171u, 0u, 0xFF0C2238u }, image.ToPremultipliedArgb());
        Assert.Throws<ArgumentException>(() => new StraightRgbaImage(2, 1, new byte[4]));
    }

    [Fact]
    public void effectはImagesと同じAPIで三倍化して供給し親imgは不透明の480x360()
    {
        var probe = NewProbe();
        var effect = probe.Parent.Main.imgs.effect;
        // Images.as:57-59（恒等 ColorTransform・Matrix の scale(3,3)）と :84-86（new BitmapData(w*3,h*3,true,0) へ draw）。
        var draw = Assert.IsType<DrawCall>(Assert.Single(probe.SetupRecords));
        Assert.Equal(new DrawCall(effect.Id, draw.Source, new MatrixValue(3, 0, 0, 3, 0, 0), new ColorTransformValue(1, 1, 1, 1, 0, 0, 0, 0),
            BlendMode.NORMAL, new RectangleValue(0, 0, 348, 270), false), draw);
        Assert.NotEqual(effect.Id, draw.Source);
        Assert.Equal((348, 270, true), (effect.width, effect.height, effect.Transparent));
        Assert.Equal(EffectFingerprint, effect.Fingerprint());
        // PlayScreen.as:349 new BitmapData(480,360,false,0)。
        var img = probe.Parent.img;
        Assert.Equal((480, 360, false, 0xFF000000u, 0xFF000000u), (img.width, img.height, img.Transparent, img.ReadStored(0, 0), img.ReadStored(479, 359)));
        Assert.Empty(probe.Environment.Records);
        Assert.Null(probe.Window);
        Assert.Equal((0, MouseCursor.AUTO, true), (probe.Frame, probe.Cursor, probe.Parent.myPC.button_flag));
    }

    [Fact]
    public void 生成の回は更新せず初期値は原作の式どおりで次の回に初回更新する()
    {
        var probe = NewProbe();
        var img = probe.Parent.img;
        var effect = probe.Parent.Main.imgs.effect;
        probe.RequestWindow();
        var created = probe.RunFrame();
        var window = View(probe.Window!);
        var button = Button(window);
        var windowImage = WindowImage(window);

        // 生成の回（PlayScreen.as:2153-2160）: windowSet の draw だけで moveBase は呼ばない。タイトルなしなので TextBmp・wallBox はない。
        var frameHead = Head(probe, 1, 0, 0, false).ToArray();
        var draw = Assert.IsType<DrawCall>(created.Records[frameHead.Length]);
        Assert.Equal(frameHead.Concat(new FlashRecord[]
        {
            new DrawCall(windowImage.Id, draw.Source, new MatrixValue(3, 0, 0, 3, 0, 0), new ColorTransformValue(1, 1, 1, 1, 0, 0, 0, 0),
                BlendMode.NORMAL, new RectangleValue(0, 0, 300, 240), false),
            new WindowCreated(1),
        }).Concat(Tail(1, over: false)), created.Records);

        // 初期値（経路調査§3.1）: 100×80 → 300×240、tx=(480−300)/2=90、ty=(360−240)/2=60、x=90、y=−240。xx/yy は宣言既定値0のまま。
        Assert.Equal((300, 240, true), (windowImage.width, windowImage.height, windowImage.Transparent));
        Assert.Equal(NoTitleWindowFingerprint, windowImage.Fingerprint());
        Assert.Equal((90, 60, 90d, -240d, 0, 0), (window.tx, window.ty, window.x, window.y, window.xx, window.yy));
        Assert.Equal((false, false, true, true), (window.over_flag, window.close_flag, window.close_btn_flag, window.active_flag));
        Assert.Equal((0, ""), ((int)Get(window, "close_cnt")!, (string)Get(window, "title_name")!));
        Assert.Null(window.tmp_head);
        Assert.Same(img, Get(window, "img"));
        Assert.Same(probe.Parent, Get(window, "myparent"));
        // 子（CloseButton.as:16-26・WindowBase.as:70-72）: (90+300−39, −240+9)=(351,−231)、sourceRect (264,240,27,27)。
        Assert.Equal((351d, -231d, 0, 0), (button.x, button.y, button.xx, button.yy));
        Assert.Equal((264, 240, 27, 27, false), (button.rect_x, button.rect_y, button.rect_width, button.rect_height, button.over_flag));
        Assert.Equal((false, false, false), Flags(button));
        Assert.Same(img, button.img);
        Assert.Same(effect, Get(button, "effect_img"));
        Assert.Same(probe.Parent, Get(button, "myparent"));
        Assert.Equal(0xFF204060u, img.ReadStored(240, 180));
        Assert.Equal((1, 1, (int?)1, (int?)null), (probe.Frame, probe.WindowSerial, probe.CreatedFrame, probe.LastUpdatedFrame));

        // 初回更新（経路調査§3.1）: 前回の yy(0) != ty(60) で y += (60+240)*0.2+1 → −179。窓を描いてから子の座標を xx/yy から設定して子を駆動。
        var first = probe.RunFrame();
        Assert.Equal(Head(probe, 2, 0, 0, false).Concat(Update(probe, window, 1, yy: -179, rectX: 264, windowOver: false)).Concat(Tail(2, over: false)),
            first.Records);
        Assert.Equal((-179d, 90, -179, 351d, -170d, 351, -170), (window.y, window.xx, window.yy, button.x, button.y, button.xx, button.yy));
        Assert.Equal(FirstUpdateScreenFingerprint, img.Fingerprint());
        Assert.Equal(((int?)2, (int?)null), (probe.LastUpdatedFrame, probe.ReleasedFrame));
    }

    [Fact]
    public void 開き移動はtwips格納の式どおりで十七回目に目標へ吸着し以後は静止する()
    {
        var probe = NewProbe();
        probe.RequestWindow();
        probe.RunFrame();
        var window = View(probe.Window!);
        var observed = new List<(double, int, double)>();
        for (int i = 0; i < OpenY.Length; i++)
        {
            probe.RunFrame();
            observed.Add((window.y, window.yy, Button(window).y));
        }
        Assert.Equal(OpenY.Select((y, i) => (y, OpenYY[i], OpenYY[i] + 9d)), observed);
        Assert.Equal(StaticNormalScreenFingerprint, probe.Parent.img.Fingerprint());
    }

    [Fact]
    public void 三サンプルでクリックが成立しSE145を一回だけ要求して閉鎖し偽を返した回に参照を解除する()
    {
        var probe = NewProbe();
        var (window, _) = OpenStatic(probe);
        var button = Button(window);
        var img = probe.Parent.img;

        // frame 20: 領域内・非押下（相対 (9,11)）。子は内部受付を立てて MouseOver（hover 絵 291）。窓の over が集約され、
        // 所有者が button_flag=false・BUTTON を書く。
        var hover = Run(probe, (360, 80, false))[0];
        Assert.Equal(Head(probe, 20, 360, 80, false).Concat(Update(probe, window, 1, 60, 291, windowOver: true)).Concat(Tail(20, over: true)), hover.Records);
        Assert.Equal((true, false, false), Flags(button));
        Assert.Equal(StaticHoverScreenFingerprint, img.Fingerprint());

        // frame 21: 領域内・押下。down_flag と押下絵（318）。押下だけでは閉じない。
        var press = Run(probe, (360, 80, true))[0];
        Assert.Equal(Head(probe, 21, 360, 80, true).Concat(Update(probe, window, 1, 60, 318, windowOver: true)).Concat(Tail(21, over: true)), press.Records);
        Assert.Equal((true, true, false), Flags(button));
        Assert.False(window.close_flag);
        Assert.Equal(StaticPressedScreenFingerprint, img.Fingerprint());

        // frame 22: 領域内・非押下。MouseClick → sndPlay(145) → 子描画 → true（CloseButton.as:78-85）。窓は over を加算してから
        // reSet → close_flag=true → cursor=AUTO → button_flag=true（WindowBase.as:111-119）を書き、moveBase は継続の true。
        // 窓の true/AUTO は途中書込みで、所有者が集約した over により button_flag=false・BUTTON が最終値になる（PlayScreen.as:2196-2216）。
        var click = Run(probe, (360, 80, false))[0];
        Assert.Equal(Head(probe, 22, 360, 80, false).Concat(new FlashRecord[]
        {
            new MoveBaseCalled(1),
            WindowDraw(probe, window, 60),
            new SoundRequested(145),
            ButtonDraw(probe, 318, 69),
            new CursorWrite(MouseCursor.AUTO),
            new ButtonFlagWritten(true),
            new MoveBaseReturned(1, true),
            new OverAggregated(OverSource.Window, true, true),
        }).Concat(Tail(22, over: true)), click.Records);
        Assert.Equal(new[] { 145 }, click.Sounds);
        Assert.Equal((MouseCursor.BUTTON, false), (click.Cursor, probe.Parent.myPC.button_flag));
        Assert.True(window.close_flag);
        // 閉鎖成立の回は退出移動へ落ちない（y=60 を保持）。reSet(子 x, 子 y) は座標を変えず受付状態と sourceRect を戻す。
        Assert.Equal((60d, 60), (window.y, window.yy));
        Assert.Equal((false, false, false), Flags(button));
        Assert.Equal((false, 264, 240, 351d, 69d), (button.over_flag, button.rect_x, button.rect_y, button.x, button.y));
        Assert.Same(window.Target, probe.Window);
        Assert.Equal(StaticPressedScreenFingerprint, img.Fingerprint());

        // frame 23..40: closeMove（子は呼ばない）。frame 41: 前回の yy==ty で描画せず false → その回に参照を解除する（menuFrame :2249）。
        var closing = new List<(double, int)>();
        for (int i = 0; i < CloseY.Length; i++)
        {
            var frame = probe.RunFrame();
            Assert.Equal(Head(probe, 23 + i, 360, 80, false).Concat(new FlashRecord[]
            {
                new MoveBaseCalled(1), WindowDraw(probe, window, CloseYY[i]), new MoveBaseReturned(1, true), new OverAggregated(OverSource.Window, false, false),
            }).Concat(Tail(23 + i, over: false)), frame.Records);
            closing.Add((window.y, window.yy));
        }
        Assert.Equal(CloseY.Zip(CloseYY), closing);
        Assert.Equal((-280, 1), (window.ty, (int)Get(window, "close_cnt")!));
        Assert.Equal(((int?)40, (int?)null), (probe.LastUpdatedFrame, probe.ReleasedFrame));

        var released = probe.RunFrame();
        Assert.Equal(Head(probe, 41, 360, 80, false).Concat(new FlashRecord[]
        {
            new MoveBaseCalled(1), new MoveBaseReturned(1, false), new WindowReleased(1),
        }).Concat(Tail(41, over: false)), released.Records);
        Assert.Null(probe.Window);
        Assert.Equal((1, (int?)40, (int?)41), (probe.SoundRequestCount, probe.LastUpdatedFrame, probe.ReleasedFrame));
        Assert.Equal((-280d, -280), (window.y, window.yy));
    }

    [Fact]
    public void 静止した窓の閉じるボタンの判定範囲は親座標でx351から378とy69から96()
    {
        var probe = NewProbe();
        OpenStatic(probe);
        // 経路調査§3.1: ×は (351,69)、int 相対座標 0..27 が領域内。領域内は MouseOver（hover 絵 291）、外へ出た回は MouseOut（264）。
        var frames = Run(probe, (351, 69, false), (350, 69, false), (378, 96, false), (379, 96, false), (378, 97, false), (351, 68, false),
            (378, 69, false), (351, 96, false));
        Assert.Equal(new[] { true, false, true, false, false, false, true, true }, frames.Select(f => f.Cursor == MouseCursor.BUTTON));
        Assert.Equal(new int?[] { 291, 264, 291, 264, 264, 264, 291, 291 }, frames.Select(f => ButtonRect(probe, f)));
        Assert.Empty(frames.SelectMany(f => f.Sounds));
    }

    [Fact]
    public void 外で押してから入って離してもクリックせず次の通常クリックで閉じる()
    {
        var probe = NewProbe();
        var (window, _) = OpenStatic(probe);
        var button = Button(window);
        // 外・押下 → 内・押下（内部受付がないので down にならず hover 絵）→ 内・非押下（受付を立てるだけ）。SE もクリックもない（経路調査§3.2）。
        var frames = Run(probe, (10, 10, true), (360, 80, true), (360, 80, false));
        Assert.Empty(frames.SelectMany(f => f.Sounds));
        Assert.Equal(new int?[] { 264, 291, 291 }, frames.Select(f => ButtonRect(probe, f)));
        Assert.False(window.close_flag);
        Assert.Equal((true, false, false), Flags(button));
        // 次に通常の押下 → 離しで成立する（設計書 P3）。
        var again = Run(probe, (360, 80, true), (360, 80, false));
        Assert.Equal(new[] { 145 }, again.SelectMany(f => f.Sounds));
        Assert.True(window.close_flag);
    }

    [Fact]
    public void 内で押して外への移動と離しを同じサンプルで処理するとクリックが成立する()
    {
        var probe = NewProbe();
        var (window, _) = OpenStatic(probe);
        var frames = Run(probe, (360, 80, false), (360, 80, true), (10, 10, false));
        // 離し判定（CloseButton.as:78-86）は領域外の解除（:95-100）より前（経路調査§3.2）。
        Assert.Equal(new[] { 0, 0, 1 }, frames.Select(f => f.Sounds.Count));
        Assert.Equal(new int?[] { 291, 318, 318 }, frames.Select(f => ButtonRect(probe, f)));
        Assert.True(window.close_flag);
        // 成立の回の子の over は前回の true のまま窓へ加算されるので、ポインタが外でも最終カーソルは BUTTON。
        Assert.Equal(MouseCursor.BUTTON, frames[2].Cursor);
    }

    [Fact]
    public void 内で押した後に外で押下中のサンプルを挟むとクリックは成立しない()
    {
        var probe = NewProbe();
        var (window, _) = OpenStatic(probe);
        var button = Button(window);
        // 外・押下の回に over が立っていれば MouseOut と内部受付の解除（CloseButton.as:95-100）。以後の離しは不成立（設計書 P4）。
        var frames = Run(probe, (360, 80, false), (360, 80, true), (10, 10, true), (10, 10, false), (360, 80, false));
        Assert.Empty(frames.SelectMany(f => f.Sounds));
        Assert.Equal(new int?[] { 291, 318, 264, 264, 291 }, frames.Select(f => ButtonRect(probe, f)));
        Assert.False(window.close_flag);
        Assert.Equal((true, false, false), Flags(button));
    }

    [Fact]
    public void フレームの間に起きた押下と解放は取り込まずクリックを合成しない()
    {
        var probe = NewProbe();
        var (window, _) = OpenStatic(probe);
        Run(probe, (360, 80, false));
        // MouseDown/MouseUp（PlayScreen.as:7012-7019）は ms_flag だけを書く。フレーム先頭で取り込むのは最後の値だけ（W01）。
        probe.MsFlag = true;
        probe.MsFlag = false;
        var skipped = probe.RunFrame();
        Assert.Equal(new InputCaptured(360, 80, false), skipped.Records[1]);
        Assert.Empty(skipped.Sounds);
        Assert.Equal((true, false, false), Flags(Button(window)));
        var frames = Run(probe, (360, 80, true), (360, 80, false));
        Assert.Equal(new[] { 0, 1 }, frames.Select(f => f.Sounds.Count));
    }

    public static TheoryData<string, bool, bool> 入力源 => new()
    {
        { "PlayScreen", false, true },     // PlayScreen・生存: myPC.mouse_x − x（CloseButton.as:35-38）
        { "PlayScreen", true, false },     // PlayScreen・死亡: mouseX（:40-43）
        { "同名の別クラス", false, false }, // クラスの値は型ごと（同じ単純名の別の型は PlayScreen ではない）: mouseX（:46-49）
        { "別親", false, false },           // 別親: mouseX
    };

    [Theory]
    [MemberData(nameof(入力源))]
    public void 入力源はPlayScreenかつ生存ならPC座標で死亡と別親では自身のmouseX(string parent, bool dead, bool pcSource)
    {
        var probe = NewProbe(parent switch
        {
            "PlayScreen" => null,
            "同名の別クラス" => (environment, effect, text) => new SameName.PlayScreen(environment, effect, text),
            _ => (environment, effect, text) => new ProbeOtherParent(environment, effect, text),
        });
        probe.Parent.myPC.die_flag = dead;
        // PC 座標は×の内側（相対 (9,11)）、stage 由来の mouseX/mouseY は外側（相対 (−341,−59)）。逆の組合せも確かめる（経路調査§3.2）。
        Assert.Equal(pcSource, Hovered(probe, pc: (360, 80), stage: (10, 10)));
        Assert.Equal(!pcSource, Hovered(probe, pc: (10, 10), stage: (360, 80)));
    }

    private static bool Hovered(WindowProbe probe, (int X, int Y) pc, (int X, int Y) stage)
    {
        var button = NewButton(probe, 351, 69);
        (probe.Parent.myPC.mouse_x, probe.Parent.myPC.mouse_y) = pc;
        probe.SetStageMouse(stage.X, stage.Y);
        Assert.False(button.moveAction());
        Assert.Equal(button.over_flag, Flags(button).Mouse);
        Assert.Equal(button.over_flag ? 291 : 264, button.rect_x);
        return button.over_flag;
    }

    [Theory]
    [InlineData(351.5, 69d, 351, 69, true)]   // 相対 x −0.5 → int 0（領域内）
    [InlineData(350.1, 69d, 378, 69, true)]   // 27.9（PC 経路は 27.899999999999977）→ 27
    [InlineData(352d, 69d, 351, 69, false)]   // −1
    [InlineData(350d, 69d, 378, 69, false)]   // 28
    [InlineData(351d, 69.5, 351, 69, true)]   // 相対 y −0.5
    [InlineData(351d, 68.1, 351, 96, true)]   // 27.9（PC 経路は 27.900000000000006）
    [InlineData(351d, 70d, 351, 69, false)]   // −1
    [InlineData(351d, 68d, 351, 96, false)]   // 28
    public void 相対座標はintへ格納してから各軸零以上二十七以下で判定する(double x, double y, int pointerX, int pointerY, bool inside)
    {
        // CloseButton へ供給された相対値の変換（経路調査§3.2）。PC 経路（myPC.mouse_x − x）と mouseX 経路（stage − 自位置の twips 差）の両方。
        foreach (bool dead in new[] { false, true })
        {
            var probe = NewProbe();
            probe.Parent.myPC.die_flag = dead;
            (probe.Parent.myPC.mouse_x, probe.Parent.myPC.mouse_y) = (pointerX, pointerY);
            probe.SetStageMouse(pointerX, pointerY);
            var button = NewButton(probe, x, y);
            Assert.Equal((x, y), (button.x, button.y));
            Assert.False(button.moveAction());
            Assert.Equal(inside, button.over_flag);
        }
    }

    [Fact]
    public void 閉じるボタン非表示の間は子を呼ばず受付状態を凍結し再表示後の離しでクリックが成立する()
    {
        var probe = NewProbe();
        var (window, _) = OpenStatic(probe);
        var button = Button(window);
        Run(probe, (360, 80, false), (360, 80, true));
        window.close_btn_flag = false;
        // 非表示の回は子の座標設定・呼出し・描画がなく（WindowBase.as:106）、窓の over は false。子の受付状態は押下のまま凍結する。
        var hidden = Run(probe, (10, 10, false), (360, 80, false));
        Assert.Equal(Head(probe, 22, 10, 10, false).Concat(new FlashRecord[]
        {
            new MoveBaseCalled(1), WindowDraw(probe, window, 60), new MoveBaseReturned(1, true), new OverAggregated(OverSource.Window, false, false),
        }).Concat(Tail(22, over: false)), hidden[0].Records);
        Assert.Empty(hidden.SelectMany(f => f.Sounds));
        Assert.Equal((true, true, false), Flags(button));
        Assert.Equal((true, 318), (button.over_flag, button.rect_x));
        // 再表示後の最初の回は外・非押下でも、保持していた down_flag で離し判定が成立する（ホストは先回りして解除しない。経路調査§3.2）。
        window.close_btn_flag = true;
        var shown = Run(probe, (10, 10, false))[0];
        Assert.Equal(new[] { 145 }, shown.Sounds);
        Assert.True(window.close_flag);
    }

    [Fact]
    public void reSetは座標を変えず受付状態とsourceRectを戻す()
    {
        var probe = NewProbe();
        var button = NewButton(probe, 351, 69);
        (probe.Parent.myPC.mouse_x, probe.Parent.myPC.mouse_y) = (360, 80);
        button.moveAction();
        probe.Parent.mouse_flag = true;
        button.moveAction();
        Set(button, "click_flag", true);
        button.rect_y = 0;
        Assert.Equal((true, true, true, true, 318), (Flags(button).Mouse, Flags(button).Down, Flags(button).Click, button.over_flag, button.rect_x));
        // reSet(10,20) は引数を使わない（CloseButton.as:131-139、経路調査§3.1）。
        Assert.Same(AsUndefined.Value, button.reSet(10, 20));
        Assert.Equal((351d, 69d), (button.x, button.y));
        Assert.Equal((false, false, false), Flags(button));
        Assert.Equal((false, 264, 240), (button.over_flag, button.rect_x, button.rect_y));
    }

    [Fact]
    public void 先行UIのoverでもbutton_flagは偽になりカーソルはBUTTONになる()
    {
        var probe = NewProbe();
        // 窓のない回: 先行UI（PlayScreen.as:2151 の menuIcon の位置）の over だけで :2198 と :2216 が働く。
        probe.PrecedingUiOver = true;
        var empty = probe.RunFrame();
        Assert.Equal(Head(probe, 1, 0, 0, false, preceding: true).Concat(Tail(1, over: true)), empty.Records);
        Assert.Equal((MouseCursor.BUTTON, false), (empty.Cursor, probe.Parent.myPC.button_flag));

        probe.PrecedingUiOver = false;
        var (window, _) = OpenStatic(probe);
        // 窓の over が偽（ポインタは外）でも、先に集約した先行UIの over が残る。
        probe.PrecedingUiOver = true;
        int n = probe.Frame + 1;
        var frame = probe.RunFrame();
        Assert.Equal(Head(probe, n, 0, 0, false, preceding: true).Concat(Update(probe, window, 1, 60, 264, windowOver: false, preceding: true))
            .Concat(Tail(n, over: true)), frame.Records);
        Assert.Equal((MouseCursor.BUTTON, false), (frame.Cursor, probe.Parent.myPC.button_flag));
        probe.PrecedingUiOver = false;
        Assert.Equal((MouseCursor.AUTO, true), (probe.RunFrame().Cursor, probe.Parent.myPC.button_flag));
    }

    [Fact]
    public void 終端境界では吸着した回に描画してtrueを返し次の回は描画せずfalseで参照を解除する()
    {
        var probe = NewProbe();
        var (window, _) = OpenStatic(probe);
        // 長い退出アニメーションの代わりに置く境界状態（経路調査§3.1）: close_cnt=1・ty=−280・y=yy=−275。
        window.close_flag = true;
        Set(window, "close_cnt", 1);
        window.ty = -280;
        window.y = -275;
        window.yy = -275;
        // y += (−280+275)*0.1−6 → −281.5（twips でもそのまま）は ty+2 未満なので −280 へ吸着し、描画して true。
        var arrive = probe.RunFrame();
        Assert.Equal(Head(probe, 20, 0, 0, false).Concat(new FlashRecord[]
        {
            new MoveBaseCalled(1), WindowDraw(probe, window, -280), new MoveBaseReturned(1, true), new OverAggregated(OverSource.Window, false, false),
        }).Concat(Tail(20, over: false)), arrive.Records);
        Assert.Equal((-280d, 90, -280, false), (window.y, window.xx, window.yy, window.over_flag));
        Assert.Same(window.Target, probe.Window);
        var end = probe.RunFrame();
        Assert.Equal(Head(probe, 21, 0, 0, false).Concat(new FlashRecord[] { new MoveBaseCalled(1), new MoveBaseReturned(1, false), new WindowReleased(1) })
            .Concat(Tail(21, over: false)), end.Records);
        Assert.Null(probe.Window);
        Assert.Equal((-280d, -280), (window.y, window.yy));
    }

    [Fact]
    public void 閉鎖後の旧窓は更新も描画もSEも出さず再生成した窓は別識別子で受付状態を持ち越さない()
    {
        var probe = NewProbe();
        var (old, _) = OpenStatic(probe);
        var oldButton = Button(old);
        var oldImage = WindowImage(old);
        Run(probe, (360, 80, false), (360, 80, true), (360, 80, false));
        for (int i = 0; i <= CloseY.Length; i++) probe.RunFrame();
        Assert.Null(probe.Window);
        int released = probe.Frame;

        // 旧窓の×の位置で押して離す（設計書 P5）: 所有者は旧窓を呼ばず、窓・×の描画も SE もない。
        var after = Run(probe, (360, 80, true), (360, 80, false));
        Assert.Equal(Head(probe, released + 1, 360, 80, true).Concat(Tail(released + 1, over: false)), after[0].Records);
        Assert.Equal(Head(probe, released + 2, 360, 80, false).Concat(Tail(released + 2, over: false)), after[1].Records);
        Assert.Equal((-280d, -280, true), (old.y, old.yy, old.close_flag));

        // 押下したまま再生成を要求（Preview の R）: 別識別子の新しい窓と子。押下は窓の生成前に始まったので受付状態にならない。
        probe.MsFlag = true;
        probe.RequestWindow();
        var created = probe.RunFrame();
        var window = View(probe.Window!);
        var button = Button(window);
        Assert.Contains(new WindowCreated(2), created.Records);
        Assert.Equal((2, (int?)(released + 3), (int?)null, (int?)null), (probe.WindowSerial, probe.CreatedFrame, probe.LastUpdatedFrame, probe.ReleasedFrame));
        Assert.NotSame(old, window);
        Assert.NotSame(oldButton, button);
        Assert.NotEqual(oldImage.Id, WindowImage(window).Id);
        Assert.Equal((false, false, false), Flags(button));
        Assert.Equal((264, false, -240d, false), (button.rect_x, button.over_flag, window.y, window.close_flag));

        // 押下のまま開き移動と静止（18回）。×が押下中のポインタの下へ来ても内部受付がないので down にならない。
        var opening = Run(probe, Enumerable.Repeat((360, 80, true), OpenY.Length).ToArray());
        Assert.Empty(opening.SelectMany(f => f.Sounds));
        Assert.Equal((false, false, false), Flags(button));
        Assert.Equal((true, 291), (button.over_flag, button.rect_x));
        // 離しても受付を立てるだけ。改めて押して離すと成立する。
        var release = Run(probe, (360, 80, false));
        Assert.Empty(release[0].Sounds);
        Assert.Equal((true, false, false), Flags(button));
        var click = Run(probe, (360, 80, true), (360, 80, false));
        Assert.Equal(new[] { 145 }, click.SelectMany(f => f.Sounds));
        Assert.Equal(2, probe.SoundRequestCount);

        // 参照解除後の記録に旧窓（識別子1・旧窓の画像）は現れない。
        var later = after.Concat(new[] { created }).Concat(opening).Concat(release).Concat(click).SelectMany(f => f.Records).ToArray();
        Assert.DoesNotContain(later, r => r is MoveBaseCalled { Window: 1 } or MoveBaseReturned { Window: 1 } or WindowReleased { Window: 1 });
        Assert.DoesNotContain(later, r => r is CopyPixelsCall c && (c.Source == oldImage.Id || c.Target == oldImage.Id));
        Assert.Equal((-280d, -280), (old.y, old.yy));
    }

    [Fact]
    public void 窓が存在する間の生成要求は既存窓を書き換えずその回だけで消える()
    {
        var probe = NewProbe();
        var (window, _) = OpenStatic(probe);
        probe.RequestWindow();
        var frame = probe.RunFrame();
        Assert.Equal(Head(probe, 20, 0, 0, false).Concat(new FlashRecord[] { new WindowRequestIgnored(1) })
            .Concat(Update(probe, window, 1, 60, 264, windowOver: false)).Concat(Tail(20, over: false)), frame.Records);
        Assert.Same(window.Target, probe.Window);
        Assert.Equal((1, (int?)1), (probe.WindowSerial, probe.CreatedFrame));
        // 要求はその回だけ（PlayScreen.as:2166-2168 の esc_key・click_flag の消去と同じ）。
        Assert.DoesNotContain(probe.RunFrame().Records, r => r is WindowRequestIgnored or WindowCreated);
    }

    // SE 要求は番号で重複を抑制せず、発生順のまま各要素1回の再生に当たる（原作 Sounds の played_list の抑制は持たない。W13）。
    // RunFrame の外で出た要求は次のフレームの記録・Sounds・件数に入る。
    [Fact]
    public void SE要求は重複を含めて発生順に返しフレームの外の要求は次のフレームに入る()
    {
        var probe = NewProbe();
        var outside = NewButton(probe, 351, 69);
        (probe.Parent.myPC.mouse_x, probe.Parent.myPC.mouse_y) = (360, 80);
        Click(probe, outside);
        Click(probe, outside);
        probe.Parent.mouse_flag = false;
        var frame = probe.RunFrame();
        Assert.Equal(new[] { 145, 145 }, frame.Sounds);
        Assert.Equal(2, probe.SoundRequestCount);
        Assert.Equal(new FlashRecord[] { new SoundRequested(145), new SoundRequested(145) }, frame.Records.OfType<SoundRequested>());
        Assert.True(frame.Records.ToList().IndexOf(new SoundRequested(145)) < frame.Records.ToList().IndexOf(new FrameBegan(1)));
        Assert.Empty(probe.RunFrame().Sounds);
        Assert.Equal(2, probe.SoundRequestCount);

        // 領域内・非押下 → 押下 → 非押下（CloseButton.as:61-85）で1回成立させる。
        static void Click(WindowProbe probe, ButtonView button)
        {
            probe.Parent.mouse_flag = false;
            Assert.False(button.moveAction());
            probe.Parent.mouse_flag = true;
            Assert.False(button.moveAction());
            probe.Parent.mouse_flag = false;
            Assert.True(button.moveAction());
        }
    }

    // 親と背景色は構築時に固定する（Preview は PlayScreen の代わりの型・既定色だけ。テストは WindowProbeOptions.NewParent で親を選ぶ）。
    // 親のクラスの値（constructor）は実体の型で決まり、書き換える口がない。
    [Fact]
    public void 親は構築後に差し替えられず設定項目は素材とタイトルと親の作り方と窓のクラスだけ()
    {
        Assert.False(typeof(WindowProbe).GetProperty(nameof(WindowProbe.Parent))!.CanWrite);
        Assert.Null(typeof(ProbeParent).GetProperty("constructor"));
        Assert.Same(AsClass.Of<As3Transpiler.Generated.PlayScreen>(), AsOps.Get(NewProbe().Parent, "constructor"));
        Assert.Equal(new[] { "Background", "Effect", "NewParent", "Title", "TitleText", "WindowClass" },
            typeof(WindowProbeOptions).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(0xFF204060u, WindowProbeOptions.DefaultBackdropColor);
    }

    [Fact]
    public void 記録はフレームごとに消費され次のフレームへ持ち越さない()
    {
        var probe = NewProbe();
        probe.RequestWindow();
        var first = probe.RunFrame();
        var second = probe.RunFrame();
        Assert.Equal(new FlashRecord[] { new FrameBegan(1), new FrameEnded(1) }, new[] { first.Records[0], first.Records[^1] });
        Assert.Equal(new FlashRecord[] { new FrameBegan(2), new FrameEnded(2) }, new[] { second.Records[0], second.Records[^1] });
        Assert.DoesNotContain(second.Records, r => r is FrameBegan { Frame: 1 } or WindowCreated);
        Assert.Empty(probe.Environment.Records);
        Assert.Equal((2, MouseCursor.AUTO), (second.Number, second.Cursor));
    }

    [Fact]
    public void 完成画像はRGBA8で取り出せる()
    {
        var probe = NewProbe();
        OpenStatic(probe);
        var rgba = new byte[WindowProbe.Width * WindowProbe.Height * 4];
        probe.CopyScreenRgba(rgba);
        byte[] At(int x, int y) => rgba[((y * WindowProbe.Width + x) * 4)..((y * WindowProbe.Width + x) * 4 + 4)];
        Assert.Equal(new byte[] { 0x20, 0x40, 0x60, 0xFF }, At(0, 0));       // 背景色
        Assert.Equal(new byte[] { 0x2A, 0x03, 0xC7, 0xFF }, At(93, 63));     // 窓
        Assert.Equal(new byte[] { 0xC8, 0x79, 0x9C, 0xFF }, At(363, 81));    // ×の α=155 の合成
        Assert.Throws<ArgumentException>(() => probe.CopyScreenRgba(new byte[16]));
    }
}
