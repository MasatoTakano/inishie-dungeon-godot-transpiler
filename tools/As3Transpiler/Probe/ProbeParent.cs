using As3Transpiler.Probe;
using As3Transpiler.Runtime;

namespace As3Transpiler.Probe
{
    // 親の状態: 原作 PlayScreen のうち、原作3クラス（Effect・CloseButton・WindowBase）が `*` 型の myparent・コンストラクター引数を通して
    // 読み書きするメンバー（経路調査 W04/W06/W09/W11/W13）と、所有者（WindowProbe）が使う状態だけを持つ。生成物へは動的な値として渡し、
    // 生成物は実行時に名前でメンバーを解決する（Runtime の AsOps.Get・Set・Call。公開メンバーの C# の名前 = AS3 の名前）。
    // 宣言型の根拠: PlayScreen.as:13 Main:*、:15 snds:Sounds、:19 img:BitmapData、:207 mouse_flag:Boolean、:211-213 mouse_x・mouse_y:int、
    // :229 myPC:PlayerChara、:231 myFont:FontClass。全メンバーはホストの FlashEnvironment の画像・記録を使う（別環境の画像は Runtime が拒否する）。
    //
    // 原作の `myparent.constructor == PlayScreen`（WindowBase.as:117・CloseButton.as:33）は、実体の実行時の型のクラスの値の一致で決まる
    // （AsOps.Get の constructor は AsClass.Of(実行時の型)）。親が PlayScreen かどうかは、派生のどれを作るかで選ぶ: 下の PlayScreen（代わりの型）
    // か、PlayScreen でない親（ProbeOtherParent ほか、この型の別の派生）。
    public abstract class ProbeParent
    {
        protected ProbeParent(FlashEnvironment environment, BitmapData effect, StraightRgbaImage? titleText)
        {
            img = new BitmapData(environment, WindowProbe.Width, WindowProbe.Height, false, 0);   // PlayScreen.as:349
            Main = new ProbeMain(new ProbeImages(effect));
            myPC = new ProbePlayer(environment);
            snds = new ProbeSounds(environment);
            myFont = new ProbeFont(environment, titleText);
        }

        public BitmapData img { get; }
        // PlayScreen.mouse_flag（:207）。所有者がフレーム先頭で ms_flag から写す（:1292）。
        public bool mouse_flag { get; set; }
        // PlayScreen.mouse_x/mouse_y:int（:211-213）。所有者がフレーム先頭で stage.mouseX/mouseY を int 化して写す（:1289-1290）。
        // 原作3クラスは読まない（myPC 経由でだけ読む）。
        public int mouse_x { get; set; }
        public int mouse_y { get; set; }
        // PlayScreen.Main は `*`。原作の値は Main インスタンス（Main.as:47 imgs:Images）。
        public ProbeMain Main { get; }
        public ProbePlayer myPC { get; }
        public ProbeSounds snds { get; }
        public ProbeFont myFont { get; }
    }

    // PlayScreen でない親（別親）。
    public sealed class ProbeOtherParent(FlashEnvironment environment, BitmapData effect, StraightRgbaImage? titleText)
        : ProbeParent(environment, effect, titleText);

    // PlayerChara のうち3クラスが使うメンバー（PlayerChara.as:12-16 mouse_x:int・mouse_y:int・button_flag:Boolean、Chara.as:49 die_flag:Boolean）。
    // button_flag の書込みは、書いた側（所有者の PlayScreen.as:1647/:2198 と WindowBase.as:119）によらず記録する。初期値は PlayerChara.as:16 の true。
    public sealed class ProbePlayer
    {
        private readonly FlashEnvironment _environment;
        private bool _buttonFlag = true;

        internal ProbePlayer(FlashEnvironment environment) => _environment = environment;

        public int mouse_x { get; set; }
        public int mouse_y { get; set; }
        public bool die_flag { get; set; }

        public bool button_flag
        {
            get => _buttonFlag;
            set
            {
                _buttonFlag = value;
                _environment.Record(new ButtonFlagWritten(value));
            }
        }
    }

    public sealed class ProbeMain
    {
        internal ProbeMain(ProbeImages imgs) => this.imgs = imgs;

        public ProbeImages imgs { get; }
    }

    // Images.as:23 effect:BitmapData（:84-86 で3倍化済み）。
    public sealed class ProbeImages
    {
        internal ProbeImages(BitmapData effect) => this.effect = effect;

        public BitmapData effect { get; }
    }

    // SE 要求の受け口（Sounds.as:276 sndPlay(param1:int):void。W13）。要求の記録だけで、原作 Sounds.sndPlay（Sounds.as:276-306）のミュートと
    // played_list の重複抑制は持たない。
    public sealed class ProbeSounds
    {
        private readonly FlashEnvironment _environment;

        internal ProbeSounds(FlashEnvironment environment) => _environment = environment;

        public void sndPlay(int param1) => _environment.Record(new SoundRequested(param1));
    }

    // 文字画像の外部境界（FontClass.as:120 TextBmp(param1:String, param2:int):BitmapData。W11）。原作 FontClass.TextBmp（FontClass.as:120-170）は
    // 呼出しごとに新しい透過画像を返すので、供給された固定画像から毎回新しい BitmapData を作る。文字列とスタイルは記録して照合に使い、
    // 文字の解決はしない。
    public sealed class ProbeFont
    {
        private readonly FlashEnvironment _environment;
        private readonly StraightRgbaImage? _text;
        private readonly uint[]? _stored;

        internal ProbeFont(FlashEnvironment environment, StraightRgbaImage? text)
        {
            _environment = environment;
            _text = text;
            _stored = text?.ToPremultipliedArgb();
        }

        public BitmapData TextBmp(string param1, int param2)
        {
            if (_text is null) throw new InvalidOperationException($"文字画像が供給されていません: TextBmp(\"{param1}\", {param2})");
            var image = BitmapData.FromEmbeddedSymbol(_environment, _text.Width, _text.Height, _stored!);
            _environment.Record(new TextBmpCalled(param1, param2, image.Id));
            return image;
        }
    }
}

namespace As3Transpiler.Generated
{
    // 原作 PlayScreen の代わりの型（クラスの値の一致の相手）。原作3クラスが参照する入力クラスは、互いのほかは PlayScreen だけで、使い方は
    // クラスの値（`AsClass.Of<PlayScreen>()`）だけ。本物の PlayScreen は原作のほぼ全クラスを参照するので、3クラスだけを動かすホストは、
    // この型を PlayScreen として生成器へ渡す（テストは `new Translator(このアセンブリ, Runtime)` で3クラスを fresh に生成する）。
    // 名前空間を生成物と同じにしてあるのは、全ソースの生成物（GeneratedAll。本物の PlayScreen と一緒に生成したもの）の3ファイルを、
    // 本物の代わりにこの型へ束縛してコンパイルできるようにするため（Preview）。
    [As3Package("")]
    public sealed class PlayScreen(FlashEnvironment environment, BitmapData effect, StraightRgbaImage? titleText)
        : ProbeParent(environment, effect, titleText);
}
