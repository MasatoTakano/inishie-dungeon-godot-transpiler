using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using As3Transpiler.Runtime;
using static As3Transpiler.Translation.DiagnosticCodes;

namespace As3Transpiler.Translation;

// 宣言表のクラス（1 AS3 ファイルの型宣言。無名 package の1クラス）。
internal sealed class ClassDecl(SourceFile file, AstNode node, AstNode body)
{
    public SourceFile File { get; } = file;
    public AstNode Node { get; } = node;
    public AstNode Body { get; } = body;
    public string Name => Node.Name;
    // ClassID の位置はメタデータから始まるため、クラス単位の診断は名前の位置で出す。
    public AstNode NameNode => Node.At("nameIndex") ?? Node;
    public bool Dynamic { get; set; }
    // import 宣言の名前（`flash.display.Sprite`・`flash.geom.*`）。型の名前の解決に使う。
    public List<string> Imports { get; } = new();
    // 基底。入力のクラス・Runtime の型・解決できなかった名前（診断済み）のどれか1つ。extends のないクラスはどれも持たない。
    public ClassDecl? Base { get; set; }
    public Type? RuntimeBase { get; set; }
    public string? UnknownBase { get; set; }
    public Dictionary<string, FieldDecl> Fields { get; } = new(StringComparer.Ordinal);
    // コンストラクター以外のメソッド。
    public Dictionary<string, MethodDecl> Methods { get; } = new(StringComparer.Ordinal);
    public MethodDecl? Constructor { get; set; }
    public List<EmbedDecl> Embeds { get; } = new();
    // 継承の鎖の先の Runtime の型。鎖の先が解決できなかった基底なら UnknownRoot（メンバーの有無を決められない）。
    public Type? RuntimeRoot => Base != null ? Base.RuntimeRoot : RuntimeBase;
    public bool UnknownRoot => Base != null ? Base.UnknownRoot : UnknownBase != null;

    public bool DerivesFrom(ClassDecl other)
    {
        for (var c = this; c != null; c = c.Base)
            if (c == other) return true;
        return false;
    }
}

internal sealed record FieldDecl(ClassDecl Owner, AstNode Node, bool Private, TypeRef Type);
// Default は省略できる引数の既定値（C# の定数の式）。
internal sealed record ParamDecl(AstNode Node, TypeRef Type, string? Default);
internal sealed record MethodDecl(ClassDecl Owner, AstNode Node, bool Private, bool IsConstructor, bool IsOverride, TypeRef Return, IReadOnlyList<ParamDecl> Parameters)
{
    public int Required => Parameters.Count(p => p.Default == null);
}
// クラスの Embed メタデータ（生成物へ含めず、ヘッダに記録する。設計 §4.5）。
internal sealed record EmbedDecl(AstNode Node, IReadOnlyList<(string Key, string Value)> Attributes);

// 生成対象の宣言表。全ファイルから1つ作る（設計 §4.1）。
// 回復の単位（パッケージ直下の宣言・クラスの属性・メンバー宣言）は、失敗を診断として記録して次の単位へ進む。
// 即時に全体を失敗にするのは入力の誤り（DiagnosticCode.Fatal: AST の契約・クラス名の重複・継承の循環）だけ。
internal sealed class Model
{
    private readonly Dictionary<(ClassDecl, string), object?> _resolved = new();

    private Model(RuntimeApi api) => Api = api;

    public RuntimeApi Api { get; }
    // 入力の全ファイル（入力順）。クラスを取り出せたものだけが Classes に入る。
    public List<SourceFile> Files { get; } = new();
    public List<ClassDecl> Classes { get; } = new();
    public Dictionary<string, ClassDecl> ByName { get; } = new(StringComparer.Ordinal);
    // 入力の全ファイルの (source, LF正規化テキストSHA256) の指紋。生成物は他ファイルの宣言にも依存する。
    public string SetFingerprint { get; private set; } = "";

    public static Model Build(IReadOnlyList<string> jsons, RuntimeApi api)
    {
        if (jsons.Count == 0) throw new ArgumentException("AST入力がありません。", nameof(jsons));
        var model = new Model(api);
        foreach (var json in jsons)
        {
            var file = new SourceFile(json);
            file.CheckContract();
            model.Files.Add(file);
            file.Classification = Classification.Of(file.Source, Classification.Asset(file) != null);
            // Flex（mx/）は変換対象外（設計 §4.7）。Main が使う2クラスは、同じ名前で Runtime にある。
            if (file.Classification == FileClassification.Flex) continue;
            Syntax.ReportUnsupported(file);
            if (model.Extract(file) is not { } cls) continue;
            if (!model.ByName.TryAdd(cls.Name, cls)) throw file.Error(cls.NameNode, DuplicateClass, $"クラス名が重複しています: {cls.Name}", cls.Name);
            file.Class = cls;
            model.Classes.Add(cls);
        }
        foreach (var cls in model.Classes) model.ResolveBase(cls);
        foreach (var cls in model.Classes) CheckCycle(cls);
        foreach (var cls in model.Classes) model.DeclareMembers(cls);
        foreach (var cls in model.Classes) CheckOverrides(cls);
        var inputs = model.Files.OrderBy(f => f.Source, StringComparer.Ordinal).Select(f => $"{f.Source}\t{f.Hash}\n");
        model.SetFingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(inputs)))).ToLowerInvariant();
        return model;
    }

    // 型の名前の解決。入力のクラス → 明示 import → ワイルドカード import → 最上位（パッケージなし）の順。
    // 戻りは ClassDecl・Runtime の Type・null（入力にも Runtime にも無い）。
    public object? ResolveType(ClassDecl from, string name)
    {
        if (_resolved.TryGetValue((from, name), out var known)) return known;
        object? found = ByName.GetValueOrDefault(name);
        found ??= from.Imports.Where(i => i.EndsWith("." + name, StringComparison.Ordinal)).Select(Api.Find).FirstOrDefault(t => t != null);
        found ??= from.Imports.Where(i => i.EndsWith(".*", StringComparison.Ordinal)).Select(i => Api.Find(i[..^1] + name)).FirstOrDefault(t => t != null);
        found ??= Api.Find(name);
        return _resolved[(from, name)] = found;
    }

    // 宣言型（設計 §4.2）。解決できない型は、使った箇所を Runtime に無い型として診断し、動的な値（`*`）として扱う
    // （その宣言を参照する式を1つずつ診断しない。診断のあるファイルは生成物を持たない）。
    public TypeRef DeclaredType(ClassDecl cls, AstNode node)
    {
        var declared = node.Text("declaredType");
        if (declared.Length == 0) return node.Id == "FunctionID" && node.Flag("constructor") ? TypeRef.Void : TypeRef.Any;
        return ParseType(cls, node.At("typeIndex") ?? node, declared);
    }

    public TypeRef ParseType(ClassDecl cls, AstNode at, string text)
    {
        switch (text)
        {
            case "int": return TypeRef.Int;
            case "uint": return TypeRef.UInt;
            case "Number": return TypeRef.Number;
            case "Boolean": return TypeRef.Boolean;
            case "String": return TypeRef.String;
            case "*": return TypeRef.Any;
            case "void": return TypeRef.Void;
            case "Object": return TypeRef.Object;
        }
        if (text.StartsWith("Vector.<", StringComparison.Ordinal) && text.EndsWith('>'))
        {
            var element = ParseType(cls, at, text["Vector.<".Length..^1]);
            if (element.Kind == Kind.Void) throw cls.File.Error(at, AstShape, $"未対応の宣言型: {text}", text);
            // 要素型 Object は C# の object（`*` と同じ格納）。
            return TypeRef.Vector(element.Kind == Kind.Object ? TypeRef.Any : element);
        }
        switch (ResolveType(cls, text))
        {
            case ClassDecl declaration: return TypeRef.Of(declaration);
            case Type type when !type.IsGenericTypeDefinition: return TypeRef.FromClr(type);
        }
        cls.File.Report(cls.File.Diagnose(at, UnregisteredType, $"Runtime に無い型です: {text}", text));
        return TypeRef.Any;
    }

    // クラスの取り出し（無名 package・単一クラス・クラス宣言の頭部）。取り出せなければ診断して null。
    private ClassDecl? Extract(SourceFile file)
    {
        ClassDecl? extracted = null;
        file.Recover(() =>
        {
            Syntax.Require(file, file.Root, "FileID", 1);
            var package = file.Root.Children[0];
            Syntax.Require(file, package, "PackageID", 2);
            if (package.Name != "") throw file.Error(package, NamedPackage, "名前付きpackageは未対応です。", package.Name);
            var items = package.Children[1];
            Syntax.Require(file, items, "BlockID");
            var classes = items.Children.Where(n => n.Id == "ClassID").ToArray();
            if (classes.Length != 1) throw file.Error(items, SingleClass, "単一クラスが必要です。", classes.Length.ToString(CultureInfo.InvariantCulture));
            var node = classes[0];
            var body = node.Children.Single(n => n.Id == "BlockID");
            Syntax.Name(file, node);
            var cls = new ClassDecl(file, node, body);
            foreach (var item in items.Children)
            {
                if (item == node) continue;
                if (item.Id == "ImportID") cls.Imports.Add(item.Text("importName"));
                else if (Syntax.Supported(item.Id)) file.Report(file.Diagnose(item, PackageItem, "import 以外のパッケージ直下の宣言は未対応です。", item.Id));
            }
            if (node.Text("namespace") != "public") file.Report(file.Diagnose(cls.NameNode, NonPublicClass, "publicクラスだけ対応します。", node.Text("namespace")));
            // 修飾は dynamic だけ（static・final は未対応ノード StaticID・FinalID として報告済み）。
            cls.Dynamic = Syntax.Modifiers(node).Contains("dynamic");
            var fileName = file.Source.Split('/')[^1];
            if (fileName != node.Name + ".as") file.Report(file.Diagnose(cls.NameNode, FileName, $"クラス名とファイル名が一致しません: {node.Name}（{fileName}）", node.Name));
            // Embed は生成物へ含めない（設計 §4.5）。ほかのメタデータは未対応。
            foreach (var meta in node.Children.Where(n => n.Id == "MetaTagsID").SelectMany(n => n.Children))
            {
                if (meta.Id != "BasicMetaID" || meta.Text("tagName") != "Embed")
                {
                    file.Report(file.Diagnose(meta, Metadata, "Embed 以外のメタデータは未対応です。", meta.Text("tagName")));
                    continue;
                }
                var attributes = meta.Data.TryGetProperty("attributes", out var array)
                    ? array.EnumerateArray().Select(a => (a.GetProperty("key").GetString() ?? "", a.GetProperty("value").GetString() ?? "")).ToArray()
                    : Array.Empty<(string, string)>();
                cls.Embeds.Add(new EmbedDecl(meta, attributes));
            }
            extracted = cls;
        });
        return extracted;
    }

    private void ResolveBase(ClassDecl cls)
    {
        if (cls.Node.At("baseClassIndex") is not { } baseNode) return;
        var file = cls.File;
        if (baseNode.Id != "IdentifierID")
        {
            file.Report(file.Diagnose(baseNode, Inheritance, "未対応の基底指定です。", baseNode.Id));
            cls.UnknownBase = baseNode.Id;
            return;
        }
        switch (ResolveType(cls, baseNode.Name))
        {
            case ClassDecl declaration:
                cls.Base = declaration;
                break;
            case Type type when !type.IsGenericTypeDefinition && !type.IsSealed:
                cls.RuntimeBase = type;
                // 構築の分離（plan §3 の契約 6・7）: 割当て専用のコンストラクターと、環境の読取りが要る。
                if (!RuntimeApi.HasAllocator(type) || !RuntimeApi.HasEnvironment(type))
                    file.Report(file.Diagnose(baseNode, UnregisteredConstructor,
                        $"継承する Runtime の型に、割当て専用のコンストラクターか {Names.Environment} がありません: {baseNode.Name}", $"{baseNode.Name}(FlashEnvironment)"));
                break;
            default:
                cls.UnknownBase = baseNode.Name;
                file.Report(file.Diagnose(baseNode, UnregisteredType, $"Runtime に無い型です: {baseNode.Name}", baseNode.Name));
                break;
        }
    }

    private static void CheckCycle(ClassDecl cls)
    {
        var seen = new HashSet<ClassDecl>();
        for (var c = cls; c != null; c = c.Base)
            if (!seen.Add(c)) throw cls.File.Error(cls.NameNode, InheritanceCycle, $"継承が循環しています: {cls.Name}", cls.Name);
    }

    // メンバー宣言の回復点: 失敗したメンバーは捨てて次のメンバーへ進む（そのメンバーの参照は、解決できない名前として診断される）。
    private void DeclareMembers(ClassDecl cls)
    {
        var file = cls.File;
        foreach (var member in cls.Body.Children)
        {
            // 宣言の自部分（本体・初期化式を除く）に未対応ノードがあれば、追加の診断なしに捨てる（ファイル全体で報告済み）。
            if (Syntax.FirstUnsupported(Syntax.Head(member)) != null) continue;
            file.Recover(() =>
            {
                if (member.Id is not ("VariableID" or "FunctionID")) throw file.Error(member, UnsupportedMember, "未対応のメンバーです。", member.Id);
                bool function = member.Id == "FunctionID";
                bool constructor = function && member.Flag("constructor");
                if (member.Children.FirstOrDefault(n => n.Id == "MetaTagsID") is { } metadata)
                    throw file.Error(member, Metadata, "メンバーのメタデータは未対応です。", string.Join(",", metadata.Children.Select(m => m.Text("tagName"))));
                Syntax.Name(file, member);
                if (member.Text("namespace") is not ("public" or "private" or "protected" or "internal"))
                    throw file.Error(member, Access, "未対応のアクセス修飾です。", member.Text("namespace"));
                bool isPrivate = member.Text("namespace") == "private";
                if (!constructor && member.Name == cls.Name) throw file.Error(member, NameConflict, $"クラス名と同名のメンバーは未対応です: {member.Name}", member.Name);
                if (cls.Fields.ContainsKey(member.Name) || cls.Methods.ContainsKey(member.Name) || constructor && cls.Constructor != null)
                    throw file.Error(member, DuplicateMember, $"同名のメンバーが重複しています: {member.Name}", member.Name);
                if (!function)
                {
                    if (member.Flag("const")) throw file.Error(member, Const, "constは未対応です。", member.Name);
                    cls.Fields.Add(member.Name, new FieldDecl(cls, member, isPrivate, DeclaredType(cls, member)));
                    return;
                }
                var method = Method(cls, member, isPrivate);
                if (constructor) cls.Constructor = method;
                else cls.Methods.Add(member.Name, method);
            });
        }
    }

    public MethodDecl Method(ClassDecl cls, AstNode node, bool isPrivate)
    {
        var file = cls.File;
        if (!node.Flag("hasBody")) throw file.Error(node, NoBody, "本体のない関数は未対応です。", node.Name);
        var list = node.At("parametersIndex")!;
        Syntax.Require(file, list, "ContainerID");
        var names = new HashSet<string>(StringComparer.Ordinal);
        var parameters = new List<ParamDecl>();
        foreach (var parameter in list.Children)
        {
            Syntax.Require(file, parameter, "ArgumentID");
            Syntax.Name(file, parameter);
            if (!names.Add(parameter.Name)) throw file.Error(parameter, DuplicateLocal, $"引数の名前が重複しています: {parameter.Name}", parameter.Name);
            var type = DeclaredType(cls, parameter);
            string? value = null;
            if (parameter.At("initializerIndex") is { } initializer)
                value = Literals.Constant(initializer, type, parameter: true)
                    ?? throw file.Error(parameter, OptionalParameter, "引数の既定値は、C# の定数にできるリテラルだけ対応します。", $"{type} {initializer.Id}");
            else if (parameters.Any(p => p.Default != null))
                throw file.Error(parameter, OptionalParameter, "省略できる引数の後の必須の引数は未対応です。", parameter.Name);
            parameters.Add(new ParamDecl(parameter, type, value));
        }
        return new MethodDecl(cls, node, isPrivate, node.Flag("constructor"), Syntax.Modifiers(node).Contains("override"), DeclaredType(cls, node), parameters);
    }

    // override は、基底（入力のクラスか Runtime の型）に上書きできるメソッドが要る（C# の override へそのまま写すため）。
    // 引数の既定値は、いちばん近い基底の宣言と同じでなければ診断にする: AS3 の省略した引数は、実行時に選ばれたメソッドの既定値で
    // 補われる（既定値はメソッドの情報。AVM2 overview 4.5 method_info の option_info）が、C# は呼ぶ側の静的な型の宣言の既定値を
    // 呼出しへ埋め込むので、既定値が違うと値が変わる。原作に、既定値の違う override は 0 件。
    private static void CheckOverrides(ClassDecl cls)
    {
        foreach (var method in cls.Methods.Values.Where(m => m.IsOverride))
        {
            var name = method.Node.Name;
            string?[]? inherited = null;
            for (var c = cls.Base; c != null && inherited == null; c = c.Base)
                if (c.Methods.TryGetValue(name, out var declared) && !declared.Private) inherited = declared.Parameters.Select(p => p.Default).ToArray();
            if (inherited == null && cls.RuntimeRoot is { } root
                && RuntimeApi.Instance(root, name).OfType<MethodInfo>().FirstOrDefault(m => m.IsVirtual && !m.IsFinal) is { } runtime)
                inherited = runtime.GetParameters().Select(Literals.Default).ToArray();
            if (inherited == null)
            {
                if (!cls.UnknownRoot) cls.File.Report(cls.File.Diagnose(method.Node, Override, $"overrideする基底メソッドがありません: {name}", name));
            }
            else if (!inherited.SequenceEqual(method.Parameters.Select(p => p.Default)))
                cls.File.Report(cls.File.Diagnose(method.Node, OptionalParameter, $"override の引数の既定値が基底と違います: {name}", name));
        }
    }
}

// リテラルの読取りと、生成時に決まる定数（フィールド初期化式・引数の既定値）。
internal static class Literals
{
    private static readonly HashSet<string> NumberIds = new(StringComparer.Ordinal) { "LiteralIntegerZeroID", "LiteralIntegerID", "LiteralUintID", "LiteralDoubleID" };

    public static bool IsNumber(AstNode node) => NumberIds.Contains(node.Id);

    // 数値リテラルの値。frontend は原文の文字列を持つ（10進・16進・指数・符号つき）。読めなければ null。
    public static double? Number(AstNode node)
    {
        var text = node.Text("value");
        bool negative = text.StartsWith('-');
        var body = negative ? text[1..] : text;
        double value;
        if (body.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (!ulong.TryParse(body[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex)) return null;
            value = hex;
        }
        else if (!double.TryParse(body, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return null;
        return negative ? -value : value;
    }

    // リテラルの値（数値は double、Boolean は bool、String は string、null は DBNull の印）。リテラルでなければ null。
    private static object? Value(AstNode node) => node.Id switch
    {
        "LiteralBooleanID" => node.Text("value") == "true",
        "LiteralStringID" => node.Text("value"),
        "LiteralNullID" => DBNull.Value,
        _ => IsNumber(node) ? Number(node) : null,
    };

    // リテラルを宣言型へ格納した値の C# の式（設計 §4.3「宣言型への格納」を生成時に計算する）。リテラルでない式・定数にできない組合せは null。
    // parameter が真なら C# の省略できる引数の既定値（コンパイル時の定数）に限る。
    public static string? Constant(AstNode node, TypeRef type, bool parameter)
    {
        if (Value(node) is not { } literal) return null;
        object? value = literal is DBNull ? null : literal;
        switch (type.Kind)
        {
            case Kind.Int: return Format(AsOps.ToInt32(value));
            case Kind.UInt: return Format(AsOps.ToUInt32(value));
            case Kind.Number: return Format(AsOps.ToNumber(value));
            case Kind.Boolean: return AsOps.ToBoolean(value) ? "true" : "false";
            case Kind.String: return AsOps.CoerceString(value) is { } text ? String(text) : "null";
            case Kind.Any or Kind.Object:
                if (value == null) return "null";
                return parameter ? null : value switch { double d => $"(object){Format(d)}", bool b => b ? "(object)true" : "(object)false", _ => String((string)value) };
            default:
                return value == null ? "null" : null;
        }
    }

    // Runtime のメソッドの仮引数の既定値を、Constant と同じ書き方の C# の式にする（既定値のない引数は null）。override の既定値の比較に使う。
    public static string? Default(ParameterInfo parameter) => !parameter.HasDefaultValue ? null : parameter.DefaultValue switch
    {
        null => "null",
        int i => Format(i),
        uint u => Format(u),
        double d => Format(d),
        bool b => b ? "true" : "false",
        string s => String(s),
        var other => other.ToString(),
    };

    public static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);
    public static string Format(uint value) => value.ToString(CultureInfo.InvariantCulture) + "u";
    public static string Format(double value) =>
        double.IsNaN(value) ? "double.NaN"
        : double.IsPositiveInfinity(value) ? "double.PositiveInfinity"
        : double.IsNegativeInfinity(value) ? "double.NegativeInfinity"
        : value.ToString("R", CultureInfo.InvariantCulture) + "d";

    // C# の通常の文字列リテラル。ASCII の表示文字以外は \uXXXX、" と \ はエスケープで表す（生成物は決定的な ASCII のリテラル）。
    public static string String(string value)
    {
        var text = new StringBuilder("\"");
        foreach (var c in value)
            text.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                >= ' ' and <= '~' => c.ToString(),
                _ => $"\\u{(int)c:X4}"
            });
        return text.Append('"').ToString();
    }
}

// 構文の共通検査（ノードID・識別名・修飾）。
internal static class Syntax
{
    // 生成器が受理する NodeID。原作の集計（docs/superpowers/references/2026-11-30-as3-usage-survey.md §6.8）の全種（E4X の E4XFilterID・
    // Op_AtID を含む。AccessClass だけ。設計 §4.6）に、finally（原作に 0 件。plan Task 2 の文の一覧にある）を足したもの。
    private static readonly HashSet<string> SupportedIds = new(StringComparer.Ordinal)
    {
        "AnonymousFunctionID", "ArgumentID", "ArrayIndexExpressionID", "ArrayLiteralID", "BasicMetaID", "BlockID", "BreakID", "CatchID", "ClassID",
        "ConditionalID", "ContainerID", "ContinueID", "DynamicID", "E4XFilterID", "ElseID", "FileID", "FinallyID", "ForLoopID", "FullNameID", "FunctionCallID", "FunctionID",
        "IdentifierID", "IfStatementID", "ImportID", "KeywordClassID", "KeywordExtendsID", "KeywordFunctionID", "KeywordNewID", "KeywordVarID",
        "LiteralBooleanID", "LiteralDoubleID", "LiteralIntegerID", "LiteralIntegerZeroID", "LiteralNullID", "LiteralRegexID", "LiteralStringID", "LiteralUintID",
        "MemberAccessExpressionID", "MetaTagsID", "NamespaceIdentifierID", "NilID",
        "Op_AddAssignID", "Op_AddID", "Op_AssignId", "Op_AtID", "Op_BitwiseAndAssignID", "Op_BitwiseAndID", "Op_BitwiseOrID", "Op_BitwiseXorAssignID", "Op_BitwiseXorID",
        "Op_DivideAssignID", "Op_DivideID", "Op_EqualID", "Op_GreaterThanEqualsID", "Op_GreaterThanID", "Op_InID", "Op_IsID", "Op_LeftShiftID",
        "Op_LessThanEqualsID", "Op_LessThanID", "Op_LogicalAndID", "Op_LogicalNotID", "Op_LogicalOrID", "Op_ModuloID", "Op_MultiplyAssignID", "Op_MultiplyID",
        "Op_NotEqualID", "Op_PostDecrID", "Op_PostIncrID", "Op_PreDecrID", "Op_PreIncrID", "Op_RightShiftID", "Op_SubtractAssignID", "Op_SubtractID",
        "Op_UnsignedRightShift", "OverrideID", "PackageID", "ReturnStatementID", "SuperID", "TernaryExpressionID", "TransparentContainerID", "TryID",
        "TypedExpressionID", "VariableExpressionID", "VariableID", "VoidID", "WhileLoopID",
    };

    public static bool Supported(string id) => SupportedIds.Contains(id);

    public static AstNode? FirstUnsupported(IEnumerable<AstNode> nodes) => nodes.FirstOrDefault(n => !Supported(n.Id));

    // ファイル全体の未対応ノードを出現ごとにすべて報告する（回復で捨てる範囲も含む）。回復の単位は、自部分に未対応ノードがあれば
    // 追加の診断なしに捨てる。
    public static void ReportUnsupported(SourceFile file)
    {
        foreach (var node in file.Root.Walk())
            if (!Supported(node.Id)) file.Report(file.Diagnose(node, UnsupportedNode, $"未対応ノード: {node.Id}", node.Id));
    }

    // 宣言（メンバー・ローカル・引数）の自部分: 本体と初期化式（引数の既定値を含む）を除いたノード。
    public static IEnumerable<AstNode> Head(AstNode declaration)
    {
        var pruned = new HashSet<AstNode>();
        if (declaration.At("bodyIndex") is { } body) pruned.Add(body);
        if (declaration.At("initializerIndex") is { } initializer) pruned.Add(initializer);
        if (declaration.At("parametersIndex") is { } list)
            foreach (var parameter in list.Children)
                if (parameter.At("initializerIndex") is { } value) pruned.Add(value);
        return declaration.Walk(pruned.Contains);
    }

    public static void Require(SourceFile file, AstNode node, string id, int? count = null)
    {
        if (node.Id != id || count != null && node.Children.Length != count)
            throw file.Error(node, AstShape, $"未対応のAST形状: {node.Id}（期待: {id}）", node.Id);
    }

    // AS3 の識別名を C# の識別名（@ 付き）にする。`__as3_` で始まる名前は生成物と Runtime の内部の名前。`_` だけの名前は、C# では
    // その名前の変数・メンバーが見える所で破棄（`_ = 式;`）がその変数への代入になるので、受理しない（生成物は式文の値を `_` へ捨てる）。
    public static string Name(SourceFile file, AstNode node)
    {
        var name = node.Name;
        if (name.Length == 0 || name == "_" || !(char.IsLetter(name[0]) || name[0] == '_') || name.Any(c => !char.IsLetterOrDigit(c) && c != '_')
            || name.StartsWith("__as3_", StringComparison.Ordinal))
            throw file.Error(node, Identifier, $"未対応の識別名: {name}", name);
        return "@" + name;
    }

    public static string[] Modifiers(AstNode node) =>
        node.Data.TryGetProperty("modifiers", out var modifiers) ? modifiers.EnumerateArray().Select(m => m.GetString() ?? "").ToArray() : Array.Empty<string>();
}
