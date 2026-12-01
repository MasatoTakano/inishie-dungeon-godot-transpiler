namespace As3Transpiler.Runtime;

// スコープの鎖の実行時の検索: 宣言のない裸の名前（設計 §4.7）。E4X のフィルターの with のスコープは AsOps.E4X.cs。
// 根拠は avmplus（GitHub adobe/avmplus の master）の core/MethodEnv.cpp（findproperty・findglobalproperty）。
public static partial class AsOps
{
    // ---- 宣言のない裸の名前（コンパイラーが束縛を決められず、ABC が名前空間の集合つきの名前で実行時に引く名前）。
    // スコープの鎖のうち、with でないスコープ（activation・this・クラス）は型の宣言（traits）だけを引くので、宣言のない名前は
    // 最後のグローバルオブジェクト（スクリプトごとに1つ。FlashEnvironment.__as3_global）の動的なプロパティに行き着く
    // （findglobalproperty: スクリプトの定義 → グローバルオブジェクトと delegate の鎖の動的なプロパティ）。

    // 読取り（ABC の getlex = findpropstrict + getproperty）。動的なプロパティに無ければ ReferenceError #1065（kUndefinedVarError）。
    // findglobalproperty は delegate の鎖（Object.prototype）も引くので、Object.prototype にある名前は代入の前でも見つかる。Runtime は
    // グローバルオブジェクトのプロトタイプを持たないので、その読取りは未実装にする（#1065 にしない。原作に 0 件）。
    [As3PartialStub("Object.prototype にある名前（toString・valueOf ほか）の、代入の前の裸の読取り")]
    public static object? GetLex(AsObject global, string name)
    {
        if (AsMembers.TryGetBagValue(global, name, out object? value)) return value;
        if (name is "constructor" or "toString" or "valueOf" or "toLocaleString" or "hasOwnProperty" or "propertyIsEnumerable" or "isPrototypeOf"
            or "setPropertyIsEnumerable")
            throw new AsNotImplementedException($"Object.prototype にある名前の、代入の前の裸の読取り: {name}");
        throw new AsReferenceError($"Error #1065: Variable {name} is not defined.", 1065);
    }

    // 代入（ABC の findproperty + setproperty）。strict でない findproperty は、見つからない名前でグローバルオブジェクトを返し、
    // setproperty が動的なプロパティを作る（グローバルオブジェクトは dynamic: core/AbcParser.cpp parseScriptInfos の
    // 「global object, make it dynamic」）。値は変換しない。戻りは代入式の値（右辺の値。数値の箱は double にそろえる）。
    public static object? SetLex(AsObject global, string name, object? value)
    {
        global[name] = value;
        return Normalize(value);
    }
}
