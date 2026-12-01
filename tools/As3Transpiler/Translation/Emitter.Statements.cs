using As3Transpiler.Runtime;
using static As3Transpiler.Translation.DiagnosticCodes;

namespace As3Transpiler.Translation;

// 関数の本体（ローカル・文）。
internal sealed partial class ClassEmitter
{
    private sealed record Local(string Code, TypeRef Type);

    // 1つの関数（メソッド・コンストラクター・匿名関数）の生成中の状態。匿名関数は Parent で外側の関数へ続く（AS3 のスコープの鎖）。
    private sealed class FunctionContext(FunctionContext? parent, TypeRef returns, bool constructor, string prefix, string? thisCode)
    {
        public FunctionContext? Parent { get; } = parent;
        public TypeRef Return { get; } = returns;
        public bool Constructor { get; } = constructor;
        public bool Lambda => Parent != null;
        // ローカルの C# の名前の接頭辞。メソッドは `@`、匿名関数は `__as3_f<番号>_`（C# は、ラムダの中のローカルが外側のローカルを隠すのを許さない）。
        public string Prefix { get; } = prefix;
        // 匿名関数の本体の `this`（呼出しの受け手。設計 §4.5）。メソッドでは null（C# の this）。
        public string? ThisCode { get; } = thisCode;
        public Dictionary<string, Local> Locals { get; } = new(StringComparer.Ordinal);
        // catch の変数（その節のブロックの中だけで見える）。
        public List<(string Name, Local Local)> Scoped { get; } = new();
        // 巻き上げたローカルと一時変数の宣言。
        public List<string> Declarations { get; } = new();
    }

    private void Begin(FunctionContext? parent, TypeRef returns, bool constructor, string prefix = "@", string? thisCode = null) =>
        _function = new FunctionContext(parent, returns, constructor, prefix, thisCode);

    private Local Declare(AstNode node, TypeRef type)
    {
        Syntax.Name(_file, node);
        var local = new Local(_function.Prefix + node.Name, type);
        _function.Locals.Add(node.Name, local);
        return local;
    }

    // ローカルの解決。匿名関数は外側の関数のローカルへ続く（ラムダの捕捉で参照する）。
    private Local? Lookup(string name)
    {
        for (var function = _function; function != null; function = function.Parent)
        {
            for (int i = function.Scoped.Count - 1; i >= 0; i--)
                if (function.Scoped[i].Name == name) return function.Scoped[i].Local;
            if (function.Locals.TryGetValue(name, out var local)) return local;
        }
        return null;
    }

    // 式の途中の値を置く一時変数（関数の先頭で宣言する）。
    private string Temp(TypeRef type)
    {
        var name = "__as3_t" + _unique++;
        _function.Declarations.Add($"{(type.Kind == Kind.Void ? "object" : type.CSharp)} {name} = default;");
        return name;
    }

    // 関数スコープの var は既定値で巻き上げ、初期化式は元位置で評価する（入れ子の関数の var は巻き上げない）。
    // 同じ名前の var（と、引数と同じ名前の var）は1つにする。宣言型が違うものは診断する。
    private void Hoist(AstNode block)
    {
        foreach (var variable in block.Walk(n => n.Id == "FunctionID").Where(n => n.Id == "VariableID"))
        {
            if (Syntax.FirstUnsupported(Syntax.Head(variable)) != null) continue;
            _file.Recover(() =>
            {
                if (variable.Flag("const")) throw Error(variable, Const, "constは未対応です。", variable.Name);
                var type = model.DeclaredType(cls, variable);
                if (_function.Locals.TryGetValue(variable.Name, out var existing))
                {
                    if (existing.Type != type) throw Error(variable, DuplicateLocal, $"同じ名前のローカルの宣言型が違います: {variable.Name}（{existing.Type} と {type}）", variable.Name);
                    return;
                }
                var local = Declare(variable, type);
                _function.Declarations.Add($"{type.CSharp} {local.Code} = {type.Default};");
            });
        }
    }

    // 文の回復点。失敗した文は捨てて次の文へ進む。複合文（ブロック・if・while・for・try）は自部分（構造のノードと条件式）が失敗しても
    // 入れ子の文を診断し続ける。ほかの文は部分木全体が自部分で、未対応ノード（ファイル全体で報告済み）を含むなら追加の診断なしに捨てる。
    private void Statement(AstNode node)
    {
        switch (node.Id)
        {
            case "BlockID":
                Line("{"); _indent++;
                foreach (var child in node.Children) Statement(child);
                _indent--; Line("}");
                return;
            case "IfStatementID": If(node); return;
            case "WhileLoopID":
                Location(node);
                Line(node.Children.Length == 2 ? $"while ({Own(node.Children[0], () => Condition(node.Children[0]))})" : "while (false)");
                if (node.Children.Length != 2) _file.Report(_file.Diagnose(node, AstShape, "未対応のAST形状: WhileLoopID", node.Id));
                else Nested(node.Children[1]);
                return;
            case "ForLoopID": For(node); return;
            case "TryID": Try(node); return;
        }
        if (Syntax.FirstUnsupported(node.Walk()) == null) _file.Recover(() => Simple(node));
    }

    // 入れ子の文は必ずブロックにする。
    private void Nested(AstNode node)
    {
        if (node.Id == "BlockID")
        {
            Statement(node);
            return;
        }
        Line("{"); _indent++;
        Statement(node);
        _indent--; Line("}");
    }

    // 複合文の条件式（回復点）。失敗しても入れ子の文の診断を続ける。
    private string Own(AstNode part, Func<string> translate)
    {
        var code = "false";
        if (Syntax.FirstUnsupported(part.Walk()) == null) _file.Recover(() => code = translate());
        return code;
    }

    // 子は if・else if の ConditionalID の並びと、最後の任意の ElseID（記述順に評価）。
    private void If(AstNode node)
    {
        if (node.Children.Length == 0) _file.Report(_file.Diagnose(node, AstShape, "未対応のAST形状: 分岐のないIfStatementID", node.Id));
        for (var i = 0; i < node.Children.Length; i++)
        {
            var branch = node.Children[i];
            if (i > 0 && i == node.Children.Length - 1 && branch is { Id: "ElseID", Children.Length: 1 })
            {
                Location(branch);
                Line("else");
                Nested(branch.Children[0]);
                break;
            }
            if (branch is not { Id: "ConditionalID", Children.Length: 2 })
            {
                _file.Report(_file.Diagnose(branch, AstShape, $"未対応のAST形状: {branch.Id}（期待: ConditionalID）", branch.Id));
                continue;
            }
            Location(branch);
            Line($"{(i == 0 ? "if" : "else if")} ({Own(branch.Children[0], () => Condition(branch.Children[0]))})");
            Nested(branch.Children[1]);
        }
    }

    // for（初期化; 条件; 更新）と for-in。初期化は for の前の文として出し、更新は C# の for の更新部に置く（continue が更新を通る）。
    private void For(AstNode node)
    {
        if (node.Children is not [{ Id: "ContainerID" } head, var body])
        {
            _file.Report(_file.Diagnose(node, AstShape, "未対応のAST形状: ForLoopID", node.Id));
            return;
        }
        if (head.Children is [{ Id: "Op_InID", Children.Length: 2 } enumeration])
        {
            ForIn(node, enumeration, body);
            return;
        }
        var condition = "true";
        var update = "";
        if (head.Children is not [var initial, var test, var step]) _file.Report(_file.Diagnose(head, AstShape, "未対応のAST形状: for の頭部", head.Id));
        else if (Syntax.FirstUnsupported(head.Walk()) == null)
            _file.Recover(() =>
            {
                Location(node);
                // 初期化: なし・式・var の並び（ContainerID の中の VariableExpressionID）。
                foreach (var part in initial.Id == "ContainerID" ? initial.Children : new[] { initial })
                {
                    var statement = part.Id == "VariableExpressionID" ? Single(part, "VariableID") : part;
                    if (statement.Id != "NilID" && !(statement.Id == "VariableID" && statement.At("initializerIndex") == null)) Line(StatementCode(statement) + ";");
                }
                if (test.Id != "NilID") condition = Condition(test);
                if (step.Id != "NilID") update = StatementCode(step);
            });
        Location(node);
        Line($"for (; {condition}; {update})");
        Nested(body);
    }

    // for-in（原作 3 件。AccessClass）。列挙は Runtime の AsOps.ForInKeys（列挙の順が未確定なので未実装の印。設計 §4.6）。
    private void ForIn(AstNode node, AstNode enumeration, AstNode body)
    {
        var key = "__as3_k" + _unique++;
        var source = "null";
        var assign = "";
        if (Syntax.FirstUnsupported(enumeration.Walk()) == null)
            _file.Recover(() =>
            {
                var target = enumeration.Children[0].Id == "VariableExpressionID" ? Single(enumeration.Children[0], "VariableID") : enumeration.Children[0];
                source = Convert(Expression(enumeration.Children[1]), TypeRef.Any, enumeration);
                var place = target.Id == "VariableID"
                    ? new Slot(Variable(target).Code, Variable(target).Code, Variable(target).Type, true)
                    : Target(target, update: false);
                // for-in の変数が宣言のない裸の名前（確認済みの一覧の名前）の形は、原作に 0 件で規則を置いていない（設計 §4.7）。
                if (place is LexName lex)
                    throw Error(target, UnsupportedExpression, $"宣言のない裸の名前を for-in の変数にする形は未対応です: {lex.Name}", "宣言のない名前の for-in の変数");
                assign = Store(place, new Expr(key, TypeRef.Any), target, used: false).Code;
            });
        Location(node);
        Line($"foreach (object {key} in {Names.Ops}.ForInKeys({source}))");
        Line("{"); _indent++;
        if (assign.Length > 0) Line(assign + ";");
        Statement(body);
        _indent--; Line("}");
    }

    private AstNode Single(AstNode node, string id) =>
        node.Children is [var only] && only.Id == id ? only : throw Error(node, AstShape, $"未対応のAST形状: {node.Id}（期待: {id} が1つ）", node.Id);

    private Local Variable(AstNode variable) =>
        Lookup(variable.Name) ?? throw Error(variable, UnresolvedIdentifier, $"宣言を受理できなかったローカルです: {variable.Name}", variable.Name);

    // try・catch・finally は C# の同じ文にする。catch (e:Error) は、Runtime の AsError と、AS3 の Error に当たる C# の実行時の例外を
    // AsError に包んで受ける（AsError.TryWrap。Runtime の未実装を表す例外は受けない。設計 §4.5）。
    private void Try(AstNode node)
    {
        if (node.Children.Length == 0 || node.Children[0].Id != "BlockID")
        {
            _file.Report(_file.Diagnose(node, AstShape, "未対応のAST形状: TryID", node.Id));
            return;
        }
        Location(node);
        Line("try");
        Statement(node.Children[0]);
        foreach (var part in node.Children.Skip(1))
        {
            if (part is { Id: "FinallyID", Children: [{ Id: "BlockID" } final] })
            {
                Location(part);
                Line("finally");
                Statement(final);
            }
            else if (part is { Id: "CatchID", Children: [{ Id: "ArgumentID" } argument, { Id: "BlockID" } handler] })
            {
                var caught = "__as3_x" + _unique++;
                var name = "__as3_c" + _unique++;
                var type = TypeRef.Runtime(typeof(AsError));
                var filter = $"{Names.Runtime}.AsError.TryWrap({caught}, out var {name})";
                _file.Recover(() =>
                {
                    Syntax.Name(_file, argument);
                    var declared = model.DeclaredType(cls, argument);
                    bool isError = declared.Kind == Kind.Runtime && typeof(AsError).IsAssignableFrom(declared.Clr);
                    bool derived = declared.Kind == Kind.Input && declared.Class!.RuntimeRoot is { } root && typeof(AsError).IsAssignableFrom(root);
                    if (!isError && !derived) throw Error(argument, AstShape, $"catch の宣言型は Error とその派生だけ対応します: {declared}", declared.ToString());
                    if (declared.Clr == typeof(AsError)) return;
                    // Error の派生で受ける節は、包んだ後の型で選ぶ。
                    var wrapped = name;
                    name = "__as3_c" + _unique++;
                    filter = $"{Names.Runtime}.AsError.TryWrap({caught}, out var {wrapped}) && {wrapped} is {declared.CSharp} {name}";
                    type = declared;
                });
                Location(part);
                Line($"catch (global::System.Exception {caught}) when ({filter})");
                _function.Scoped.Add((argument.Name, new Local(name, type)));
                Statement(handler);
                _function.Scoped.RemoveAt(_function.Scoped.Count - 1);
            }
            else _file.Report(_file.Diagnose(part, AstShape, $"未対応のAST形状: {part.Id}（try の節）", part.Id));
        }
    }

    // 部分木全体が自部分の文。
    private void Simple(AstNode node)
    {
        Location(node);
        switch (node.Id)
        {
            case "VariableID":
                if (node.At("initializerIndex") != null) Line(StatementCode(node) + ";");
                return;
            case "BreakID" when node.Children.Length == 0: Line("break;"); return;
            case "ContinueID" when node.Children.Length == 0: Line("continue;"); return;
            case "ReturnStatementID":
                if (node.Children is not [var value]) throw Error(node, AstShape, "未対応のAST形状: ReturnStatementID", node.Id);
                if (value.Id == "NilID") Line(_function.Return.Kind == Kind.Void && !_function.Lambda ? "return;" : $"return {ReturnValue(null, node)};");
                else if (_function.Return.Kind == Kind.Void)
                {
                    // 戻りのない関数の `return 式;` は、式を評価して戻る。
                    Line(StatementCode(value) + ";");
                    Line(_function.Lambda ? $"return {Names.Undefined};" : "return;");
                }
                else Line($"return {ReturnValue(Expression(value), value)};");
                return;
            default:
                Line(StatementCode(node) + ";");
                return;
        }
    }

    // return の値。value が null なら undefined（暗黙の return・`return;`）。戻りの宣言型へ変換し、匿名関数では動的な値にして返す。
    private string ReturnValue(Expr? value, AstNode at)
    {
        var result = value ?? Undefined;
        if (_function.Return.Kind == Kind.Void) return Names.Undefined;
        var converted = Convert(result, _function.Return, at);
        return _function.Lambda ? Convert(new Expr(converted, _function.Return), TypeRef.Any, at) : converted;
    }

    // C# の文として書ける式（代入・増減・呼出し・構築）。ほかの式は、値を捨てる代入にする。
    private string StatementCode(AstNode node)
    {
        if (node.Id == "VariableID")
        {
            var local = Variable(node);
            return Store(new Slot(local.Code, local.Code, local.Type, true), Expression(node.At("initializerIndex")!), node, used: false).Code;
        }
        var expression = Expression(node, used: false);
        // 基底のないクラスの super() は、出すものがない（空の文になる）。
        if (expression.Type.Kind == Kind.Void && expression.Code.Length == 0) return "";
        return expression.Statement ? expression.Code : "_ = " + expression.Code;
    }
}
