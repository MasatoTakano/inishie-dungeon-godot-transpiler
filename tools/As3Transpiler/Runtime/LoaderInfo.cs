namespace As3Transpiler.Runtime;

// DisplayObject.loaderInfo（Godot での起動の設計 §4.2）。Ruffle f442d833 core/src/avm2/globals/flash/display/display_object.rs:786-806:
// 表示リストを根の方へたどり、最初の根（文書クラス・stage。core/src/display_object.rs:2764-2779 avm2_root、stage は根:
// core/src/display_object/stage.rs:195）の LoaderInfo を返す。根に着かなければ null。stage は stage の LoaderInfo（core/src/context.rs:399-411）。
public abstract partial class DisplayObject
{
    public LoaderInfo? loaderInfo
    {
        get
        {
            for (DisplayObject? node = this; node is not null; node = node.parent)
            {
                if (node is Stage) return __as3_environment.StageLoaderInfo;
                if (ReferenceEquals(node, __as3_environment.Root)) return __as3_environment.RootLoaderInfo;
            }
            return null;
        }
    }
}

// flash.display.LoaderInfo。AS3 から構築できない（環境が作る）。読込みは済んでいる（Host は SWF の全部を持って始める）。
[As3Package("flash.display")]
public class LoaderInfo : EventDispatcher
{
    private readonly FlashEnvironment _environment;

    internal LoaderInfo(FlashEnvironment environment) => _environment = environment;

    // 読み込んだバイト数（圧縮したままの SWF の大きさ。Ruffle core/src/avm2/globals/flash/display/loader_info.rs:103-130 →
    // 根の MovieClip の compressed_loaded_bytes。読込みが済んでいれば、ファイルの大きさ :81-100 と同じ）。
    [As3PartialStub("読込みの情報（FlashEnvironment.Movie）が未設定のとき")]
    public uint bytesLoaded => Movie.BytesTotal;

    // 起動の引数（FlashVars）。読むたびに新しい Object（loader_info.rs:522-548）。
    [As3PartialStub("読込みの情報（FlashEnvironment.Movie）が未設定のとき")]
    public object parameters
    {
        get
        {
            var result = new AsObject();
            foreach (var (name, value) in Movie.Parameters) result[name] = value;
            return result;
        }
    }

    private FlashMovie Movie => _environment.Movie ?? throw new AsNotImplementedException("読込みの情報（FlashEnvironment.Movie）が未設定");
}
