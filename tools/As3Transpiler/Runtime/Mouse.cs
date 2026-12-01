namespace As3Transpiler.Runtime;

// flash.ui.Mouse の静的 cursor。AS3では静的だがプレイヤー単位の状態なので、環境ごとのインスタンスで持つ
// （FlashEnvironment.Mouse。AS3 の `Mouse.cursor = v` は、生成物では `this.__as3_environment.Mouse.cursor = v`）。
// 書込みは最終値だけでなく順序付きで環境へ記録する。受理は AUTO と BUTTON だけ（原作が書くのはこの2つ。集計 §3）。
[As3Package("flash.ui")]
public sealed class Mouse
{
    private readonly FlashEnvironment _environment;
    private string _cursor = MouseCursor.AUTO;

    internal Mouse(FlashEnvironment environment) => _environment = environment;

    public string cursor
    {
        get => _cursor;
        [As3PartialStub("hand・ibeam・arrow の書込み（受理は auto と button だけ）")]
        set
        {
            // 根拠は Ruffle f442d833 だけ（ActionScript 3.0 Reference の cursor には Throws の記述が無い。en_US・airsdk.dev）。
            // null（String の引数なので undefined も null）は TypeError #2007（core/src/avm2/globals/flash/ui/mouse.rs:43
            // get_string_non_null → core/src/avm2/parameters.rs:145-153 → core/src/avm2/error.rs:1016-1022 make_error_2007）。
            // 検査は値の照合より先（同 :43 が最初の文）。
            if (value is null) throw new AsTypeError("Error #2007: Parameter cursor must be non-null.", 2007);
            // AS3 で有効だが対象外の値（MouseCursor.HAND・IBEAM・ARROW）は未実装。
            if (value is "hand" or "ibeam" or "arrow") throw new AsNotImplementedException($"対象外のカーソル値です: {value}");
            // ほかの値は ArgumentError #2008（同 :60-61 make_error_2008）。
            if (value is not (MouseCursor.AUTO or MouseCursor.BUTTON))
                throw new AsArgumentError("Error #2008: Parameter cursor must be one of the accepted values.", 2008);
            _cursor = value;
            _environment.Record(new CursorWrite(value));
        }
    }
}

// flash.ui.MouseCursor の定数（AIR仕様: AUTO="auto", BUTTON="button"）。原作が書くのは AUTO と BUTTON（集計 §3）。
[As3Package("flash.ui")]
public static class MouseCursor
{
    public const string AUTO = "auto";
    public const string BUTTON = "button";
}
