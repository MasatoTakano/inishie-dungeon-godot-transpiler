using System.Reflection;
using System.Text;
using As3Transpiler.Runtime;
using static As3Transpiler.Translation.DiagnosticCodes;

namespace As3Transpiler.Translation;

public sealed record GeneratedFile(string FileName, string Code);

// 生成器の入口（設計 §4.1）。全ファイルの AST から宣言表を1つ作り、1 AS3 ファイル → 1 `<クラス名>.g.cs` を出す。
// 外部 API の表は Runtime のアセンブリの反射（plan §3 の契約）。
public sealed class Translator
{
    private readonly RuntimeApi _api;

    public Translator() : this(typeof(AsOps).Assembly) { }

    // 外部 API を読むアセンブリ（渡した順に引き、同じ AS3 の名前は先のものを使う）。
    public Translator(params Assembly[] apiAssemblies) => _api = new RuntimeApi(apiAssemblies);

    // 1 AS3 ファイル → 1 結果（入力順）。各ファイルの分類と診断を全件集め、診断が0件でクラスを取り出せたファイルだけが生成物を持つ。
    // 即時失敗のコード（入力の誤り）は TranslationException。
    // scriptGlobals は、宣言のない裸の名前の確認済みの一覧（設計 §4.7。渡さなければ空）。一覧は入力の組と対で、合わない行は入力の誤り
    // （Input.ScriptGlobals）にする（黙って読み飛ばさない）: 入力に無い（または変換対象外の）ファイルの行と、生成に成功したファイルで
    // 宣言のない裸の名前として 1 回も使われなかった名前（ローカル・メンバー・型・最上位の名前に解決されたか、原文に無い）。
    // 診断のあるファイルは、捨てた文の中の使用を数えられないので、名前の確認をしない（診断を直した後の実行で確かめる）。
    public IReadOnlyList<FileResult> TranslateSet(IReadOnlyList<string> jsons, ScriptGlobalList? scriptGlobals = null)
    {
        scriptGlobals ??= ScriptGlobalList.Empty;
        var model = Model.Build(jsons, _api);
        // 出力先のファイルシステムは大文字小文字を区別しないことがあるため、出力ファイル名の重複はそれを区別せずに拒否する。
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var cls in model.Classes)
            if (!names.Add(cls.Name + ".g.cs"))
                throw cls.File.Error(cls.NameNode, DuplicateOutputName, $"出力ファイル名が大文字小文字を区別せずに重複します: {cls.Name}.g.cs", cls.Name + ".g.cs");
        var mismatches = scriptGlobals.Sources
            .Where(source => !model.Files.Any(f => f.Source == source && f.Classification != FileClassification.Flex))
            .Select(source => scriptGlobals.Mismatch(source, null, $"宣言のない裸の名前の一覧のファイルが、入力（変換の対象）にありません: {source}")).ToList();
        var results = model.Files.Select(f =>
        {
            if (f.Class is not { } cls) return f.Result(null);
            var listed = scriptGlobals.Names(f.Source);
            var emitter = new ClassEmitter(model, cls, listed);
            var result = f.Result(emitter.Generate(), emitter.ScriptGlobalNames);
            if (result.Success)
                mismatches.AddRange(listed.Except(result.ScriptGlobals).Select(name => scriptGlobals.Mismatch(f.Source, name,
                    $"宣言のない裸の名前の一覧の名前が、宣言のない裸の名前として使われていません: {f.Source} の {name}")));
            return result;
        }).ToArray();
        if (mismatches.Count > 0) throw new TranslationException(mismatches);
        return results;
    }

    // 全ファイルの生成が成功した場合だけ返す。1件でも失敗すれば全ファイルの診断を原文の位置順に持つ TranslationException。
    // 変換対象外（Flex。診断0件で生成物なし）は返さない。
    public IReadOnlyList<GeneratedFile> GenerateSet(IReadOnlyList<string> jsons, ScriptGlobalList? scriptGlobals = null)
    {
        var results = TranslateSet(jsons, scriptGlobals);
        if (results.Any(r => !r.Success)) throw new TranslationException(results.SelectMany(r => r.Diagnostics));
        return results.Where(r => r.Code != null).Select(r => new GeneratedFile(r.FileName!, r.Code!)).ToArray();
    }
}

// 1クラスの生成（設計 §4.5）。回復点（SourceFile.Recover）はメンバー・ローカルの宣言・文・複合文の条件式。失敗した単位は診断を
// 記録して次の単位へ進む。診断が1件でもあるファイルは生成物を返さない（SourceFile.Result）ので、捨てた単位の出力の断片は外へ出ない。
// scriptGlobals は、このファイルの宣言のない裸の名前の確認済みの一覧（設計 §4.7）。
internal sealed partial class ClassEmitter(Model model, ClassDecl cls, IReadOnlySet<string> scriptGlobals)
{
    private readonly SourceFile _file = cls.File;
    private StringBuilder _output = new();
    private int _indent;
    // 一時変数・匿名関数・catch の変数の通し番号（クラスの中で一意）。
    private int _unique;
    private FunctionContext _function = null!;

    private static string Env => "this." + Names.Environment;

    public string Generate()
    {
        Line("// ASTからの自動生成。手編集禁止。");
        Line($"// 原文: {_file.Source} / LF正規化テキストSHA256: {_file.Hash}");
        Line($"// 宣言表の入力: {model.Files.Count}ファイル / 入力集合指紋SHA256: {model.SetFingerprint}");
        foreach (var embed in cls.Embeds)
            Line($"// クラスEmbed（{_file.Source}:{Math.Max(1, embed.Node.Line)}）を生成物へ含めない: "
                + string.Join(" ", embed.Attributes.Select(a => $"{a.Key}={Literals.String(a.Value)}")));
        // 確認済みの一覧の名前（生成に成功したファイルでは、全部が生成物の中で使われている。Translator.TranslateSet が確かめる）。
        if (scriptGlobals.Count > 0)
            Line("// 宣言のない裸の名前（スクリプトのグローバルオブジェクトの動的なプロパティ。設計 §4.7）: " + string.Join(" ", scriptGlobals.Order(StringComparer.Ordinal)));
        Line("#nullable disable");
        // 生成物の形から出る警告（到達しない既定の return・使わないローカル・読まない private フィールド・同じ変数への代入・常に真の is）。
        Line("#pragma warning disable CS0162, CS0168, CS0169, CS0183, CS0184, CS0219, CS0414, CS0649, CS1717");
        Line($"using {Names.Runtime} = global::As3Transpiler.Runtime;");
        Line("namespace As3Transpiler.Generated;");
        var name = Syntax.Name(_file, cls.Node);
        var baseName = cls.Base != null ? Names.Generated(cls.Base.Name) : cls.RuntimeBase != null ? Names.Clr(cls.RuntimeBase) : null;
        if (cls.Dynamic) Line($"[{Names.Runtime}.As3Dynamic]");
        Line(baseName == null ? $"public class {name}" : $"public class {name} : {baseName}");
        Line("{"); _indent++;
        foreach (var node in cls.Body.Children.Where(n => n.Id == "VariableID"))
            if (cls.Fields.GetValueOrDefault(node.Name) is { } field && field.Node == node) _file.Recover(() => Field(field));
        _file.Recover(Construction);
        foreach (var node in cls.Body.Children.Where(n => n.Id == "FunctionID"))
            if (cls.Methods.GetValueOrDefault(node.Name) is { } method && method.Node == node) _file.Recover(() => Method(method));
        _indent--; Line("}"); Line("#line default");
        return _output.ToString();
    }

    // フィールド。初期化式は定数だけ（原作は定数だけ。集計 §6.7）。FFDec が宣言に出す初期化式は ABC の slot の既定値で、実体の割当ての
    // 時点で入っている（定数でない初期化はコンストラクターの本体の先頭に出る）。そのため C# のフィールド初期化子にする（設計 §4.5）。
    private void Field(FieldDecl field)
    {
        var node = field.Node;
        var value = field.Type.Default;
        if (node.At("initializerIndex") is { } initializer)
        {
            if (Syntax.FirstUnsupported(initializer.Walk()) != null) return;
            value = Literals.Constant(initializer, field.Type, parameter: false)
                ?? throw Error(node, FieldInitializer, "定数リテラル以外のフィールド初期化式は未対応です。", $"{field.Type} {initializer.Id}");
        }
        Location(node);
        Line($"{(field.Private ? "private" : "public")} {field.Type.CSharp} {Syntax.Name(_file, node)} = {value};");
    }

    // AS3 の構築順（本体を記述順、super() の位置で基底の初期化）を保つため、C# の基底コンストラクター先行へ読み替えず、
    // 割当て専用のコンストラクターと初期化の本体 __as3_construct_<クラス> に分ける（設計 §4.5）。
    // 関数の本体（初期化の本体・メソッド。匿名関数はその中）は、unchecked のブロックに入れる: int・uint の増減とキャストは AS3 の
    // 2^32 の剰余で、ビルドの設定（CheckForOverflowUnderflow）に依らない。
    private void Construction()
    {
        var name = "@" + cls.Name;
        var constructor = cls.Constructor;
        Begin(null, TypeRef.Void, constructor: true);
        var parameters = constructor == null ? "" : Parameters(constructor.Parameters);
        Line("#line hidden");
        if (cls.Base == null && cls.RuntimeBase == null)
        {
            Line($"public {Names.Runtime}.FlashEnvironment {Names.Environment} {{ get; }}");
            Line($"protected {name}({Names.Runtime}.FlashEnvironment {Names.Environment}) {{ this.{Names.Environment} = {Names.Environment}; }}");
        }
        else Line($"protected {name}({Names.Runtime}.FlashEnvironment {Names.Environment}) : base({Names.Environment}) {{ }}");
        Line($"public static {name} __as3_new_{cls.Name}({Names.Runtime}.FlashEnvironment {Names.Environment}{(parameters.Length == 0 ? "" : ", " + parameters)})");
        Line("{"); _indent++;
        Line($"{name} __as3_instance = new {name}({Names.Environment});");
        Line($"__as3_instance.__as3_construct_{cls.Name}({string.Join(", ", (constructor?.Parameters ?? Array.Empty<ParamDecl>()).Select(p => "@" + p.Node.Name))});");
        Line("return __as3_instance;");
        _indent--; Line("}");
        if (constructor != null) Location(constructor.Node);
        Line($"protected void __as3_construct_{cls.Name}({parameters})");
        Line("{"); _indent++;
        Line("unchecked"); Line("{"); _indent++;
        var block = constructor?.Node.At("bodyIndex");
        // super() を書いていないコンストラクター（とコンストラクターのないクラス）は、本体の先頭で基底の初期化を呼ぶ。
        bool explicitSuper = block != null && block.Walk(n => n.Id == "FunctionID").Any(n => n.Id == "SuperID");
        var body = Capture(() =>
        {
            if (!explicitSuper) BaseConstruct(cls.NameNode, Array.Empty<AstNode>());
            if (block != null) Body(block);
        });
        Declarations();
        _output.Append(body);
        _indent--; Line("}");
        _indent--; Line("}");
    }

    // super(引数) の位置で呼ぶ基底の初期化。基底が解決できなかった型（診断済み）のときは、引数の式だけを診断する。
    private void BaseConstruct(AstNode node, AstNode[] args)
    {
        if (cls.Base is { } baseClass)
        {
            var parameters = baseClass.Constructor?.Parameters ?? Array.Empty<ParamDecl>();
            CheckCount(node, baseClass.Name, args.Length, baseClass.Constructor?.Required ?? 0, parameters.Count);
            Line($"this.__as3_construct_{baseClass.Name}({string.Join(", ", args.Select((arg, i) => Convert(Expression(arg), parameters[i].Type, arg)))});");
        }
        else if (cls.RuntimeBase is { } type)
        {
            var hook = RuntimeApi.Select(RuntimeApi.ConstructHooks(type), args.Length, receiver: false, out _)
                ?? throw Error(node, UnregisteredConstructor, $"継承する Runtime の型に初期化の本体がありません: {type.Name}.__as3_construct_{RuntimeApi.As3Name(type)}（引数 {args.Length} 個）",
                    $"{RuntimeApi.As3Name(type)}.__as3_construct/{args.Length}");
            Line($"this.__as3_construct_{RuntimeApi.As3Name(type)}({Arguments(hook, args, null, null)});");
        }
        else
        {
            foreach (var arg in args) Expression(arg);
            if (cls.UnknownBase == null && args.Length != 0) throw Error(node, ArgumentCount, "基底のないクラスの super() は引数なしだけです。", "super");
        }
    }

    private void Method(MethodDecl method)
    {
        Begin(null, method.Return, constructor: false);
        Location(method.Node);
        // AS3 のメソッドは遅延束縛なので、private 以外を virtual、override を override にする。
        var modifier = method.Private ? "private" : method.IsOverride ? "public override" : "public virtual";
        Line($"{modifier} {method.Return.CSharp} {Syntax.Name(_file, method.Node)}({Parameters(method.Parameters)})");
        Line("{"); _indent++;
        Line("unchecked"); Line("{"); _indent++;
        var block = method.Node.At("bodyIndex")!;
        var body = Capture(() =>
        {
            Body(block);
            FinalReturn(block, method.Node);
        });
        Declarations();
        _output.Append(body);
        _indent--; Line("}");
        _indent--; Line("}");
    }

    // 引数の並び。引数をローカルとして登録する。
    private string Parameters(IReadOnlyList<ParamDecl> parameters) => string.Join(", ", parameters.Select(p =>
    {
        var local = Declare(p.Node, p.Type);
        return $"{p.Type.CSharp} {local.Code}{(p.Default == null ? "" : " = " + p.Default)}";
    }));

    // 本体の文。var は関数スコープへ巻き上げる（Hoist）。
    private void Body(AstNode block)
    {
        Hoist(block);
        foreach (var statement in block.Children) Statement(statement);
    }

    // 本体の終端。最後の文が return でなければ、既定値（undefined を戻りの型へ変換した値）の return を必ず出す
    // （C# の到達の判定との差でエラーにしない）。
    private void FinalReturn(AstNode block, AstNode at)
    {
        if (_function.Return.Kind == Kind.Void && !_function.Lambda) return;
        if (block.Children.Length > 0 && block.Children[^1].Id == "ReturnStatementID") return;
        Line($"return {ReturnValue(null, at)};");
    }

    // 巻き上げたローカルと一時変数の宣言（本体を生成した後に、本体の前へ出す）。
    private void Declarations()
    {
        foreach (var declaration in _function.Declarations) Line(declaration);
    }

    // 出力を別の入れ物へ集めて返す（本体を先に生成して、その前に宣言を出すため）。
    private string Capture(Action emit)
    {
        var saved = _output;
        _output = new StringBuilder();
        try
        {
            emit();
            return _output.ToString();
        }
        finally
        {
            _output = saved;
        }
    }

    private void CheckCount(AstNode node, string name, int count, int required, int declared)
    {
        if (count < required || count > declared)
            throw Error(node, ArgumentCount, $"引数の個数が一致しません（{name}: {required}〜{declared}個に {count}個）。", name);
    }

    private TranslationException Error(AstNode node, DiagnosticCode code, string message, string detail = "") => _file.Error(node, code, message, detail);
    private void Location(AstNode node) => Line($"#line {Math.Max(1, node.Line)} \"{_file.Source}\"");
    private void Line(string text) => _output.Append(' ', _indent * 4).Append(text).Append('\n');
}
