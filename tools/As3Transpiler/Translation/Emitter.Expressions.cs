using System.Reflection;
using As3Transpiler.Runtime;
using static As3Transpiler.Translation.DiagnosticCodes;

namespace As3Transpiler.Translation;

// 式（設計 §4.2〜§4.5）。受け手の型が宣言から決まるアクセスは C# のメンバーアクセスを、決まらないものは AsOps の動的な解決を出す。
internal sealed partial class ClassEmitter
{
    // Code は、そのまま受け手・被演算子・引数に置ける形（複合の式は括弧で包む）。
    //  - Number: 数値リテラルの値（格納先の型へ生成時に変換する）。
    //  - Text: null でないと決まる文字列（文字列リテラル・連結の結果・String(x)）。`+` を連結にしてよい印。
    //  - IsUndefined: 定数 undefined。
    //  - Simple: 何度評価しても同じで副作用のない式（ローカル・this・リテラル）。複合代入で受け手を一時変数へ置かなくてよい印。
    //  - Statement: C# の文として書ける式（代入・増減・呼出し・構築）。
    private sealed record Expr(string Code, TypeRef Type, double? Number = null, bool Text = false, bool IsUndefined = false, bool Simple = false, bool Statement = false);

    private static readonly Expr Undefined = new(Names.Undefined, TypeRef.Any, IsUndefined: true, Simple: true);

    // 代入・複合代入・増減の対象。Slot は C# の左辺（Write は代入の左辺、Read は旧値の読取り。受け手を一時変数へ置いたときだけ違う）。
    // Ref は ref で渡せる（ローカル・フィールド）。Receiver・Name・Key は、同じ場所を動的な口（AsOps）で読み書きするときの式。
    private abstract record Place(TypeRef Type);
    private sealed record Slot(string Write, string Read, TypeRef Type, bool Ref, string? Receiver = null, string? Name = null, string? Key = null) : Place(Type);
    private sealed record DynamicMember(string Receiver, string Name) : Place(TypeRef.Any);
    private sealed record DynamicIndex(string Receiver, string Key) : Place(TypeRef.Any);
    // 宣言のない裸の名前（スクリプトのグローバルオブジェクトの動的なプロパティ。設計 §4.7）。
    private sealed record LexName(string Name) : Place(TypeRef.Any);

    // 受け手の型から決まったメンバー。Dynamic は、名前で動的に解決するもの（dynamic な型の宣言のない名前・解決できなかった基底のメンバー）。
    private abstract record Member;
    private sealed record InputField(FieldDecl Field) : Member;
    private sealed record InputMethod(MethodDecl Method) : Member;
    private sealed record RuntimeMember(Type Owner, MemberInfo[] Members, TypeRef? Element) : Member;
    private sealed record DynamicName : Member;

    private static readonly Dictionary<string, string> CompoundOperators = new(StringComparer.Ordinal)
    {
        ["Op_AddAssignID"] = "Op_AddID", ["Op_SubtractAssignID"] = "Op_SubtractID", ["Op_MultiplyAssignID"] = "Op_MultiplyID",
        ["Op_DivideAssignID"] = "Op_DivideID", ["Op_BitwiseAndAssignID"] = "Op_BitwiseAndID", ["Op_BitwiseXorAssignID"] = "Op_BitwiseXorID",
    };

    private static readonly HashSet<string> BinaryOperators = new(StringComparer.Ordinal)
    {
        "Op_AddID", "Op_SubtractID", "Op_MultiplyID", "Op_DivideID", "Op_ModuloID", "Op_BitwiseAndID", "Op_BitwiseOrID", "Op_BitwiseXorID",
        "Op_LeftShiftID", "Op_RightShiftID", "Op_UnsignedRightShift", "Op_LessThanID", "Op_GreaterThanID", "Op_LessThanEqualsID",
        "Op_GreaterThanEqualsID", "Op_EqualID", "Op_NotEqualID",
    };

    private TypeRef ThisType => TypeRef.Of(cls);

    // used が偽なら、結果を捨てる式文（代入・複合代入は C# の文の形で返す）。
    private Expr Expression(AstNode node, bool used = true)
    {
        switch (node.Id)
        {
            case "LiteralIntegerZeroID": case "LiteralIntegerID": case "LiteralUintID": case "LiteralDoubleID":
                return NumberLiteral(node);
            case "LiteralBooleanID":
                if (node.Text("value") is not ("true" or "false")) throw Error(node, Literal, "不正なBooleanです。", node.Text("value"));
                return new Expr(node.Text("value"), TypeRef.Boolean, Simple: true);
            case "LiteralStringID":
                // value は frontend が復号した文字列（引用符・エスケープを含まない）。
                return new Expr(Literals.String(node.Text("value")), TypeRef.String, Text: true, Simple: true);
            case "LiteralNullID": return new Expr("null", TypeRef.Null, Simple: true);
            case "LiteralRegexID": return RegexLiteral(node);
            case "IdentifierID": return Identifier(node);
            case "MemberAccessExpressionID": return MemberRead(node);
            case "ArrayIndexExpressionID":
                Require(node, 2);
                return IndexRead(Expression(node.Children[0]), Expression(node.Children[1]), node);
            case "ArrayLiteralID":
                Require(node, 1);
                Syntax.Require(_file, node.Children[0], "ContainerID");
                var elements = node.Children[0].Children;
                return elements.Length == 0 ? new Expr($"new {Names.Runtime}.AsArray()", TypeRef.Array, Statement: true)
                    : new Expr($"{Names.Runtime}.AsArray.Of({string.Join(", ", elements.Select(e => Convert(Expression(e), TypeRef.Any, e)))})", TypeRef.Array, Statement: true);
            case "FunctionCallID": return Call(node);
            case "AnonymousFunctionID": return Lambda(node);
            case "Op_AssignId":
                Require(node, 2);
                return Store(Target(node.Children[0], update: false), Expression(node.Children[1]), node, used);
            case "Op_PreIncrID": case "Op_PostIncrID": case "Op_PreDecrID": case "Op_PostDecrID":
                Require(node, 1);
                return Increment(node, used);
            case "Op_SubtractID" when node.Children.Length == 1:
                var operand = Expression(node.Children[0]);
                return operand.Type.IsPrimitive ? new Expr($"(-{Convert(operand, TypeRef.Number, node)})", TypeRef.Number)
                    : new Expr($"{Names.Ops}.Negate({Convert(operand, TypeRef.Any, node)})", TypeRef.Number);
            case "Op_LogicalNotID":
                Require(node, 1);
                return new Expr($"(!{Condition(node.Children[0])})", TypeRef.Boolean);
            case "Op_LogicalAndID": case "Op_LogicalOrID":
                Require(node, 2);
                return Logical(node);
            case "TernaryExpressionID":
                Require(node, 3);
                return Ternary(node);
            case "Op_IsID":
                Require(node, 2);
                return Is(node);
            case "E4XFilterID":
                Require(node, 2);
                return Filter(node);
            case "Op_AtID":
                Require(node, 1);
                return FilterAttribute(node);
        }
        if (CompoundOperators.TryGetValue(node.Id, out var operation))
        {
            Require(node, 2);
            return Compound(node, operation, used);
        }
        if (BinaryOperators.Contains(node.Id))
        {
            Require(node, 2);
            return Binary(node.Id, Expression(node.Children[0]), Expression(node.Children[1]), node);
        }
        throw Error(node, AstShape, $"式の位置では未対応のノードです: {node.Id}", node.Id);
    }

    private void Require(AstNode node, int count) => Syntax.Require(_file, node, node.Id, count);

    // 数値リテラル。型は値で決める（整数で int の範囲なら int、uint の範囲なら uint、ほかは Number）。
    private Expr NumberLiteral(AstNode node)
    {
        if (Literals.Number(node) is not { } value || !double.IsFinite(value)) throw Error(node, Literal, "不正な数値です。", node.Text("value"));
        bool whole = node.Id != "LiteralDoubleID" && value == Math.Truncate(value) && !(value == 0 && double.IsNegative(value));
        if (whole && value >= int.MinValue && value <= int.MaxValue) return new Expr(Wrap(Literals.Format((int)value)), TypeRef.Int, value, Simple: true);
        if (whole && value >= 0 && value <= uint.MaxValue) return new Expr(Literals.Format((uint)value), TypeRef.UInt, value, Simple: true);
        return new Expr(Wrap(Literals.Format(value)), TypeRef.Number, value, Simple: true);
    }

    private static string Wrap(string literal) => literal.StartsWith('-') ? $"({literal})" : literal;

    // ---- 格納・引数・戻りの境界の変換（設計 §4.3「宣言型への格納」）。int と uint の間のキャストは 2^32 の剰余（関数の本体は
    // unchecked のブロックの中。Translator の Construction・Method）。
    private string Convert(Expr e, TypeRef to, AstNode at)
    {
        var from = e.Type;
        // 戻りのない関数の呼出しの値は undefined（ES3 13.2.1。AS3 の void の関数も同じ）。呼出しを実行してから undefined を返す。
        if (from.Kind == Kind.Void)
            return Convert(new Expr($"((global::System.Func<object>)(() => {{ {e.Code}; return {Names.Undefined}; }}))()", TypeRef.Any), to, at);
        bool empty = e.IsUndefined || from.Kind == Kind.Null;
        string code = e.Code;
        switch (to.Kind)
        {
            case Kind.Int:
                if (e.Number is { } i) return Wrap(Literals.Format(AsNumber.ToInt32(i)));
                if (empty) return "0";
                return from.Kind switch
                {
                    Kind.Int => code,
                    Kind.UInt => $"((int)({code}))",
                    Kind.Number => $"{Names.Ops}.ToInt32({code})",
                    Kind.Boolean => $"(({code}) ? 1 : 0)",
                    Kind.String => $"{Names.Ops}.ToInt32({Names.Ops}.ToNumber({code}))",
                    _ => $"{Names.Ops}.ToInt32((object)({code}))",
                };
            case Kind.UInt:
                if (e.Number is { } u) return Literals.Format(AsNumber.ToUInt32(u));
                if (empty) return "0u";
                return from.Kind switch
                {
                    Kind.UInt => code,
                    Kind.Int => $"((uint)({code}))",
                    Kind.Number => $"{Names.Ops}.ToUInt32({code})",
                    Kind.Boolean => $"(({code}) ? 1u : 0u)",
                    Kind.String => $"{Names.Ops}.ToUInt32({Names.Ops}.ToNumber({code}))",
                    _ => $"{Names.Ops}.ToUInt32((object)({code}))",
                };
            case Kind.Number:
                if (e.Number is { } n) return Wrap(Literals.Format(n));
                if (e.IsUndefined) return "double.NaN";
                if (from.Kind == Kind.Null) return "0d";
                return from.Kind switch
                {
                    Kind.Number => code,
                    Kind.Int or Kind.UInt => $"(double)({code})",
                    Kind.Boolean => $"(({code}) ? 1d : 0d)",
                    Kind.String => $"{Names.Ops}.ToNumber({code})",
                    _ => $"{Names.Ops}.ToNumber((object)({code}))",
                };
            case Kind.Boolean:
                if (e.Number is { } b) return AsOps.ToBoolean(b) ? "true" : "false";
                if (empty) return "false";
                return from.Kind switch
                {
                    Kind.Boolean => code,
                    Kind.Int or Kind.UInt => $"(({code}) != 0)",
                    Kind.Number or Kind.String => $"{Names.Ops}.ToBoolean({code})",
                    Kind.Any or Kind.Object => $"{Names.Ops}.ToBoolean((object)({code}))",
                    _ => $"(({code}) != null)",
                };
            case Kind.String:
                if (e.Number is { } s) return Literals.String(AsOps.ToString(s));
                if (empty) return "null";
                return from.Kind switch
                {
                    Kind.String => code,
                    Kind.Int or Kind.UInt or Kind.Number or Kind.Boolean => $"{Names.Ops}.ToString({code})",
                    _ => $"{Names.Ops}.CoerceString({code})",
                };
            case Kind.Any or Kind.Object:
                // 動的な値の中の数値は、箱に入れた double にそろえる（設計 §4.2）。
                if (e.Number is { } d) return $"(object){Wrap(Literals.Format(d))}";
                if (e.IsUndefined) return to.Kind == Kind.Any ? code : "null";
                if (from.Kind == Kind.Null) return "null";
                return from.Kind switch
                {
                    Kind.Any => to.Kind == Kind.Any ? code : $"{Names.Ops}.CoerceObject({code})",
                    Kind.Object => code,
                    Kind.Int or Kind.UInt => $"(object)(double)({code})",
                    _ => $"(object)({code})",
                };
            case Kind.Void or Kind.Null:
                throw Error(at, UnsupportedExpression, $"未対応の型変換: {from} → {to}", $"{from} → {to}");
            default:
                if (empty) return "null";
                return Assignable(from, to) ? code : $"{Names.Ops}.Coerce<{to.CSharp}>({code})";
        }
    }

    // 参照の型の、宣言から決まる代入の互換（同じ型か基底型）。
    private static bool Assignable(TypeRef from, TypeRef to)
    {
        if (from == to) return true;
        if (to.Kind == Kind.Input) return from.Kind == Kind.Input && from.Class!.DerivesFrom(to.Class!);
        if (to.Kind != Kind.Runtime) return false;
        var source = from.Kind == Kind.Input ? from.Class!.RuntimeRoot : from.Kind is Kind.Runtime or Kind.Array or Kind.Function or Kind.Class ? from.Clr : null;
        return source != null && to.Clr!.IsAssignableFrom(source);
    }

    // 条件（ToBoolean）。`&&`・`||`・`!` は条件のまま短絡で組む。
    private string Condition(AstNode node)
    {
        switch (node.Id)
        {
            case "Op_LogicalAndID" when node.Children.Length == 2: return $"({Condition(node.Children[0])} && {Condition(node.Children[1])})";
            case "Op_LogicalOrID" when node.Children.Length == 2: return $"({Condition(node.Children[0])} || {Condition(node.Children[1])})";
            case "Op_LogicalNotID" when node.Children.Length == 1: return $"(!{Condition(node.Children[0])})";
            default: return Convert(Expression(node), TypeRef.Boolean, node);
        }
    }

    // 値として使う `&&`・`||`（設計 §4.3）。両辺が Boolean なら C# の短絡、ほかは ToBoolean で選んだ側の値を返す。
    private Expr Logical(AstNode node)
    {
        var left = Expression(node.Children[0]);
        var right = Expression(node.Children[1]);
        bool and = node.Id == "Op_LogicalAndID";
        if (left.Type.Kind == Kind.Boolean && right.Type.Kind == Kind.Boolean) return new Expr($"({left.Code} {(and ? "&&" : "||")} {right.Code})", TypeRef.Boolean);
        return new Expr($"{Names.Ops}.{(and ? "LogicalAnd" : "LogicalOr")}({Convert(left, TypeRef.Any, node)}, () => {Convert(right, TypeRef.Any, node)})", TypeRef.Any);
    }

    // 条件演算子。両方の枝の型が同じならその型、数値どうしは Number、片方が null なら相手の型、ほかは動的な値。
    private Expr Ternary(AstNode node)
    {
        var condition = Condition(node.Children[0]);
        var first = Expression(node.Children[1]);
        var second = Expression(node.Children[2]);
        TypeRef type = first.Type == second.Type ? first.Type
            : first.Type.IsNumeric && second.Type.IsNumeric ? TypeRef.Number
            : first.Type.Kind == Kind.Null && (second.Type.IsClassLike || second.Type.Kind == Kind.String) ? second.Type
            : second.Type.Kind == Kind.Null && (first.Type.IsClassLike || first.Type.Kind == Kind.String) ? first.Type
            : TypeRef.Any;
        if (type.Kind is Kind.Null or Kind.Void) type = TypeRef.Any;
        return new Expr($"({condition} ? ({type.CSharp})({Convert(first, type, node)}) : {Convert(second, type, node)})", type);
    }

    // `x is T`。T はクラス（入力のクラス・Runtime のクラス）だけ。原作の 6 件は入力のクラス。
    private Expr Is(AstNode node)
    {
        var value = Convert(Expression(node.Children[0]), TypeRef.Any, node);
        var name = node.Children[1];
        if (name.Id == "IdentifierID") InFilter(name, name.Name);
        if (name.Id == "IdentifierID" && name.Name is not ("int" or "uint" or "Number" or "String" or "Boolean" or "Object" or "Function" or "Class"))
            switch (TypeName(name.Name))
            {
                case ClassDecl declaration: return new Expr($"({value} is {Names.Generated(declaration.Name)})", TypeRef.Boolean);
                case Type type when !type.IsGenericTypeDefinition && !(type.IsAbstract && type.IsSealed): return new Expr($"({value} is {Names.Clr(type)})", TypeRef.Boolean);
            }
        throw Error(node, UnsupportedExpression, "is の右辺はクラスの名前だけ対応します。", "is " + (name.Name.Length > 0 ? name.Name : name.Id));
    }

    // ---- 演算子（設計 §4.3）。両辺の型が決まるときは型の演算を直接出し、決まらないときは AsOps。
    private Expr Binary(string id, Expr left, Expr right, AstNode node)
    {
        static bool Numeric(TypeRef type) => type.IsNumeric || type.Kind == Kind.Boolean;
        string Number(Expr e) => Convert(e, TypeRef.Number, node);
        string Any(Expr e) => Convert(e, TypeRef.Any, node);
        string Text(Expr e) => e.Type.Kind == Kind.String ? e.Code : Any(e);
        bool primitive = left.Type.IsPrimitive && right.Type.IsPrimitive;
        bool numeric = Numeric(left.Type) && Numeric(right.Type);
        bool sameInteger = left.Type == right.Type && left.Type.Kind is Kind.Int or Kind.UInt;
        switch (id)
        {
            case "Op_AddID":
                // 連結にしてよいのは、片方が null でないと決まる文字列の式のときだけ（宣言型 String の null は数値の加算になりうる。ES3 11.6.1）。
                // 文字列型の側は string のまま、ほかは動的な値で渡す（Runtime の Concat は、string で受ける側が null でないと決まる文字列）。
                if (left.Text || right.Text) return new Expr($"{Names.Ops}.Concat({Text(left)}, {Text(right)})", TypeRef.String, Text: true);
                return numeric ? new Expr($"({Number(left)} + {Number(right)})", TypeRef.Number) : new Expr($"{Names.Ops}.Add({Any(left)}, {Any(right)})", TypeRef.Any);
            case "Op_SubtractID": return Arithmetic("-", "Subtract");
            case "Op_MultiplyID": return Arithmetic("*", "Multiply");
            case "Op_DivideID": return Arithmetic("/", "Divide");
            case "Op_ModuloID": return Arithmetic("%", "Modulo");
            case "Op_BitwiseAndID": return Bitwise("&", "BitAnd", TypeRef.Int);
            case "Op_BitwiseOrID": return Bitwise("|", "BitOr", TypeRef.Int);
            case "Op_BitwiseXorID": return Bitwise("^", "BitXor", TypeRef.Int);
            case "Op_LeftShiftID": return Bitwise(null, "ShiftLeft", TypeRef.Int);
            case "Op_RightShiftID": return Bitwise(null, "ShiftRight", TypeRef.Int);
            case "Op_UnsignedRightShift": return Bitwise(null, "UnsignedShiftRight", TypeRef.UInt);
            case "Op_LessThanID": return Relational("<", "Lt");
            case "Op_GreaterThanID": return Relational(">", "Gt");
            case "Op_LessThanEqualsID": return Relational("<=", "Le");
            case "Op_GreaterThanEqualsID": return Relational(">=", "Ge");
            case "Op_EqualID": return Equality(left, right, node);
            case "Op_NotEqualID": return new Expr($"(!{Equality(left, right, node).Code})", TypeRef.Boolean);
            default: throw Error(node, AstShape, $"未対応の演算子: {id}", id);
        }

        // `-`・`*`・`/`・`%` は double で計算する（int どうしも途中であふれさせない）。
        Expr Arithmetic(string symbol, string dynamic) => primitive
            ? new Expr($"({Number(left)} {symbol} {Number(right)})", TypeRef.Number)
            : new Expr($"{Names.Ops}.{dynamic}({Any(left)}, {Any(right)})", TypeRef.Number);

        // ビット演算は ToInt32（`>>>` は ToUInt32）。int どうしの `&`・`|`・`^` は C# の演算と同じ。
        Expr Bitwise(string? symbol, string dynamic, TypeRef type) =>
            symbol != null && left.Type.Kind == Kind.Int && right.Type.Kind == Kind.Int ? new Expr($"({left.Code} {symbol} {right.Code})", TypeRef.Int)
            : primitive ? new Expr($"{Names.Ops}.{dynamic}({Number(left)}, {Number(right)})", type)
            : new Expr($"{Names.Ops}.{dynamic}({Any(left)}, {Any(right)})", type);

        // 大小は、両辺が数値の型なら数値の比較（NaN は偽）。ほか（String は null でありうる）は AsOps。
        Expr Relational(string symbol, string dynamic) =>
            sameInteger ? new Expr($"({left.Code} {symbol} {right.Code})", TypeRef.Boolean)
            : numeric ? new Expr($"({Number(left)} {symbol} {Number(right)})", TypeRef.Boolean)
            : new Expr($"{Names.Ops}.{dynamic}({Any(left)}, {Any(right)})", TypeRef.Boolean);
    }

    // `==`（抽象等価）。両辺の型が決まるときは、その型の比較を直接出す。
    private Expr Equality(Expr left, Expr right, AstNode node)
    {
        static bool Numeric(TypeRef type) => type.IsNumeric || type.Kind == Kind.Boolean;
        static bool Reference(TypeRef type) => type.IsClassLike && type.Kind != Kind.Function;
        var (a, b) = (left.Type, right.Type);
        string code;
        if (Numeric(a) && Numeric(b))
            code = a == b ? $"({left.Code} == {right.Code})" : $"({Convert(left, TypeRef.Number, node)} == {Convert(right, TypeRef.Number, node)})";
        else if (a.Kind == Kind.String && b.Kind == Kind.String) code = $"global::System.String.Equals({left.Code}, {right.Code})";
        // null との比較: 参照の型（undefined を持たない）は null かどうか。
        else if (b.Kind == Kind.Null && (a.IsClassLike || a.Kind == Kind.String)) code = $"({left.Code} == null)";
        else if (a.Kind == Kind.Null && (b.IsClassLike || b.Kind == Kind.String)) code = $"({right.Code} == null)";
        // オブジェクトどうしは参照の一致（メソッドクロージャの等しさのある Function は AsOps）。
        else if (Reference(a) && Reference(b)) code = $"global::System.Object.ReferenceEquals({left.Code}, {right.Code})";
        else code = $"{Names.Ops}.Eq({Convert(left, TypeRef.Any, node)}, {Convert(right, TypeRef.Any, node)})";
        return new Expr(code, TypeRef.Boolean);
    }

    // ---- 名前の解決（設計 §4.5「裸の名前の解決」）: ローカル → 自クラスと基底のメンバー → クラス名・最上位の関数と定数。

    // 受け手の型のメンバー（private は宣言したクラスの中だけで見える）。宣言のない名前を動的なアクセスにするのは、受け手の静的な型
    // 自身が dynamic のときだけ（入力のクラスはそのクラスの `dynamic` の宣言、Runtime の型はその型の印。dynamic は継承されない。
    // 設計 §4.4）。dynamic でないクラスの宣言のない名前は null（呼ぶ側が診断にする）。
    private Member? FindMember(TypeRef type, string name)
    {
        switch (type.Kind)
        {
            case Kind.Input:
                for (var c = type.Class; c != null; c = c.Base)
                {
                    if (c.Fields.TryGetValue(name, out var field) && (c == cls || !field.Private)) return new InputField(field);
                    if (c.Methods.TryGetValue(name, out var method) && (c == cls || !method.Private)) return new InputMethod(method);
                }
                if (type.Class!.UnknownRoot) return new DynamicName();
                if (type.Class.RuntimeRoot is { } root && RuntimeApi.Instance(root, name) is { Length: > 0 } inherited) return new RuntimeMember(root, inherited, null);
                return type.Class.Dynamic ? new DynamicName() : null;
            case Kind.Vector:
                return RuntimeApi.Instance(typeof(AsVector<>), name) is { Length: > 0 } vector ? new RuntimeMember(typeof(AsVector<>), vector, type.Element) : null;
            case Kind.Runtime or Kind.Array or Kind.Function or Kind.Class:
                return RuntimeApi.Instance(type.Clr!, name) is { Length: > 0 } members ? new RuntimeMember(type.Clr!, members, null)
                    : RuntimeApi.IsDynamic(type.Clr!) ? new DynamicName() : null;
            default:
                return null;
        }
    }

    // 裸の名前から見える、自クラスと基底のメンバー。dynamic なクラスの実体の追加の名前（FindMember の DynamicName）は、裸の名前では
    // 引かない: ABC の findproperty は、with でないスコープ（this を含む）を型の宣言（traits の束縛）だけで引く（avmplus
    // core/MethodEnv.cpp findproperty :1345-1378。this のスコープは :1358-1378 の getBinding だけで、実体の動的なプロパティを見ない）。
    // dynamic なクラスでも、宣言のない裸の名前はスクリプトのグローバルへ行く（設計 §4.5・§4.7）。実体の追加の名前は `this.名前`。
    // 解決できなかった基底（診断済み。生成物は出ない）のクラスだけは、基底のメンバーかどうかを決められないので、名前で動的に解決する形の
    // まま通す（その基底のメンバーを使う式を 1 つずつ診断しない。設計 §4.8）。
    private Member? ScopeMember(string name) => FindMember(ThisType, name) is { } member && (member is not DynamicName || cls.UnknownRoot) ? member : null;

    // 型の名前（入力のクラスか Runtime の型）。ローカル・メンバーに同じ名前があれば、そちらが先。
    private object? TypeName(string name) =>
        Lookup(name) == null && FindMember(ThisType, name) is null or DynamicName ? model.ResolveType(cls, name) : null;

    // 宣言のないメンバー。
    private TranslationException Missing(AstNode node, TypeRef type, string name)
    {
        var owner = type.Kind == Kind.Input ? type.Class!.RuntimeRoot : type.Kind == Kind.Vector ? typeof(AsVector<>) : type.Clr;
        return owner != null
            ? Error(node, UnregisteredMember, $"Runtime に無いメンバーです: {RuntimeApi.As3Name(owner)}.{name}", $"{RuntimeApi.As3Name(owner)}.{name}")
            : Error(node, UnresolvedIdentifier, $"解決できないメンバーです: {type}.{name}", name);
    }

    // 解決できない裸の名前（ローカル・メンバー・型・最上位の名前のどれでもなく、宣言のない裸の名前の確認済みの一覧にも無い）。継承の
    // 鎖の先に Runtime の型があれば、その型のメンバーとして数える（FFDec は継承したメンバーに `this.` を付けないので、Runtime に
    // 足りないメンバーはここに出る）。無ければ解決できない名前。assigned は裸の名前への代入（`=`・複合代入・増減・for-in の対象）:
    // AS3 では、基底のメンバーでなければスクリプトのグローバルの動的なプロパティを作る式（設計 §4.7）で、生成器には Runtime に
    // 足りないメンバーと見分けられない。詳細と文言に「裸の名前への代入」を付けて、一覧に無い宣言のない名前の候補と分かるようにする。
    private TranslationException Unresolved(AstNode node, string name, bool assigned = false)
    {
        var mark = assigned ? "（裸の名前への代入）" : "";
        var note = assigned ? "（裸の名前への代入。基底のメンバーでなければ、宣言のない裸の名前の一覧〔--script-globals〕に無い名前）" : "";
        return cls.RuntimeRoot is not { } owner
            ? Error(node, UnresolvedIdentifier, $"解決できない名前です: {name}{note}", name + mark)
            : Error(node, UnregisteredMember, $"Runtime に無いメンバーです: {RuntimeApi.As3Name(owner)}.{name}{note}", $"{RuntimeApi.As3Name(owner)}.{name}{mark}");
    }

    // 最上位の関数と定数（Runtime の静的クラス AsGlobal）。
    private MemberInfo[] Global(string name) =>
        model.Api.Host("AsGlobal") is { } host ? RuntimeApi.Static(host, name) : Array.Empty<MemberInfo>();

    private Expr Identifier(AstNode node)
    {
        var name = node.Name;
        // 匿名関数の本体の this は呼出しの受け手（動的な値）。メソッドの this は自クラスの実体。
        if (name == "this") return _function.ThisCode is { } receiver ? new Expr(receiver, TypeRef.Any, Simple: true) : new Expr("this", ThisType, Simple: true);
        if (Lookup(name) is { } local) return new Expr(local.Code, local.Type, Simple: true);
        InFilter(node, name);
        var member = ScopeMember(name);
        if (member is not (null or DynamicName)) return ReadMember(new Expr("this", ThisType, Simple: true), member, name, node);
        switch (name)
        {
            case "undefined": return Undefined;
            case "NaN": return new Expr("double.NaN", TypeRef.Number, double.NaN, Simple: true);
            case "Infinity": return new Expr("double.PositiveInfinity", TypeRef.Number, double.PositiveInfinity, Simple: true);
        }
        switch (model.ResolveType(cls, name))
        {
            // クラス名を値として使う式は、型ごとに1つのクラスの値（設計 §4.4）。
            case ClassDecl declaration: return new Expr($"{Names.Runtime}.AsClass.Of<{Names.Generated(declaration.Name)}>()", TypeRef.ClassValue);
            case Type type when !type.IsGenericTypeDefinition && !(type.IsAbstract && type.IsSealed):
                return new Expr($"{Names.Runtime}.AsClass.Of<{Names.Clr(type)}>()", TypeRef.ClassValue);
            case Type: throw Error(node, UnsupportedExpression, $"値として使えない型の名前です: {name}", "型の名前の値 " + name);
        }
        if (Global(name) is { Length: > 0 } global)
            return global is [FieldInfo or PropertyInfo] ? ReadRuntime(Names.Clr(global[0].DeclaringType!), global[0], null, name, node)
                : throw Error(node, UnsupportedExpression, $"最上位の関数を値として読む式は未対応です: {name}", "最上位の関数の値");
        if (member is DynamicName) return new Expr($"{Names.Ops}.Get(this, {Literals.String(name)})", TypeRef.Any);
        if (Lex(name)) return new Expr($"{Names.Ops}.GetLex({ScriptGlobal}, {Literals.String(name)})", TypeRef.Any);
        throw Unresolved(node, name);
    }

    // ---- 宣言のない裸の名前（設計 §4.7）。ローカル・自クラスと基底のメンバー・型・最上位の名前のどれでもない裸の名前は、AS3 の
    // コンパイラーが束縛を決められず、実行時にスコープの鎖を引く（ABC の findproperty・getlex）。行き着くのは、スクリプトの
    // グローバルオブジェクトの動的なプロパティ（代入が作り、呼出しと実体をまたいで残る。代入の前の読取りは ReferenceError #1065）。
    // この扱いにするのは、確認済みの一覧（ScriptGlobalList。原作 SWF の命令で確かめた名前）にある名前だけ。一覧に無い名前は、
    // Runtime に足りないメンバー（FFDec は継承したメンバーに this. を付けない）と見分けられないので、代入があっても診断にする。
    // 一覧にある名前でも、ローカル（同じ名前の var・引数）とメンバー・型・最上位の名前が先（呼ぶ側が、ここへ来る前に解決している）。
    private readonly SortedSet<string> _usedScriptGlobals = new(StringComparer.Ordinal);
    private string ScriptGlobal => $"{Env}.__as3_global({Literals.String(cls.Name)})";
    // 生成物が GetLex・SetLex で読み書きした名前（序数順）。diagnose の結果（進捗表）に出す。
    public IReadOnlyList<string> ScriptGlobalNames => _usedScriptGlobals.ToArray();

    // 一覧にある宣言のない裸の名前か。真なら、生成物で使った名前として覚える。
    private bool Lex(string name)
    {
        if (!scriptGlobals.Contains(name)) return false;
        _usedScriptGlobals.Add(name);
        return true;
    }

    // ---- E4X のフィルター 対象.(述語) と、述語の中の @名前（設計 §4.6）。ABC は、対象の要素ごとに要素を with のスコープへ積んで述語を
    // 評価する。述語の中の @名前 は with のスコープの検索、ローカルと this はコンパイラーが決めた束縛（原作 SWF の 16 か所で確かめた）。
    // ローカルでない名前（メンバー・型・最上位の名前・宣言のない名前）は、ABC では with のスコープ（要素の子の名前）を先に引く
    // 実行時の検索になる（avmplus core/MethodEnv.cpp findproperty :1331-1343。QName でも同じ）。原作に 0 件で、規則を置かない（診断）:
    // 裸の識別子・裸の呼出し・代入先・new 名前（InFilter を呼ぶ Identifier・CallName・Target・New）、静的な受け手の型名
    // （StaticReceiver）、is の右辺、Vector.<T> の構築と変換、正規表現リテラル（RegExp の名前を引く）。述語の中の匿名関数も診断
    // （本体の名前は、捕捉した with のスコープを先に引く）。
    // _filter は、述語を生成している間だけ、要素を受け取るラムダの引数の名前（入れ子は先頭で診断にするので 1 つ）。
    private string? _filter;

    private void InFilter(AstNode node, string name)
    {
        if (_filter != null)
            throw Error(node, UnsupportedExpression, $"フィルターの述語の中の、ローカルでない裸の名前は未対応です: {name}", "フィルターの中の裸の名前");
    }

    private Expr Filter(AstNode node)
    {
        if (_filter != null) throw Error(node, UnsupportedExpression, "入れ子のフィルターは未対応です。", "入れ子のフィルター");
        var source = Convert(Expression(node.Children[0]), TypeRef.Any, node);
        _filter = "__as3_e" + _unique++;
        try
        {
            return new Expr($"{Names.Ops}.Filter({source}, {_filter} => {Condition(node.Children[1])})", TypeRef.Any, Statement: true);
        }
        finally
        {
            _filter = null;
        }
    }

    private Expr FilterAttribute(AstNode node)
    {
        var name = node.Children[0];
        if (name.Id != "IdentifierID") throw Error(node, AstShape, $"未対応のAST形状: Op_AtID（期待: 識別子。{name.Id}）", name.Id);
        if (_filter == null) throw Error(node, UnsupportedExpression, "フィルターの述語の外の @名前 は未対応です。", "フィルターの外の属性");
        return new Expr($"{Names.Ops}.FilterAttribute({_filter}, {Literals.String(name.Name)})", TypeRef.Any);
    }

    // 受け手が型の名前（静的メンバーの受け手）なら、その型。
    private object? StaticReceiver(AstNode receiver)
    {
        if (receiver.Id != "IdentifierID" || receiver.Name == "this" || TypeName(receiver.Name) is not { } type) return null;
        InFilter(receiver, receiver.Name);
        return type;
    }

    // プレイヤー単位の状態を持つ静的メンバー（Mouse.cursor・IME.enabled ほか。plan §3 の契約 6 の読み替え）: 型の静的メンバーに無く、
    // FlashEnvironment に型と同じ名前の公開プロパティがあるとき、その持ち主（`this.__as3_environment.型名`）のインスタンスメンバーとして読み書きする。
    private Expr? EnvironmentReceiver(Type type, string name) =>
        RuntimeApi.Static(type, name).Length == 0 && RuntimeApi.EnvironmentOwner(type) is { } owner
            ? new Expr($"{Env}.@{owner.Name}", TypeRef.FromClr(owner.PropertyType), Simple: true) : null;

    private TranslationException StaticInput(AstNode node, ClassDecl declaration, string name) =>
        Error(node, UnsupportedExpression, $"入力のクラスの静的アクセスは未対応です: {declaration.Name}.{name}", "入力のクラスの静的アクセス");

    private Expr MemberRead(AstNode node)
    {
        Require(node, 2);
        var (receiver, member) = (node.Children[0], node.Children[1]);
        if (member.Id != "IdentifierID") throw Error(node, AstShape, $"メンバー名が識別子でないメンバーアクセスは未対応です: {member.Id}", member.Id);
        var name = member.Name;
        switch (StaticReceiver(receiver))
        {
            case ClassDecl declaration: throw StaticInput(node, declaration, name);
            case Type type:
                if (EnvironmentReceiver(type, name) is { } owner) return ReadMember(owner, FindMember(owner.Type, name), name, node);
                var found = RuntimeApi.Static(type, name);
                if (found.Length == 0) throw Error(node, UnregisteredMember, $"Runtime に無い静的メンバーです: {RuntimeApi.As3Name(type)}.{name}", $"{RuntimeApi.As3Name(type)}.{name}");
                if (found is not [FieldInfo or PropertyInfo]) throw Error(node, UnsupportedExpression, $"静的メソッドを値として読む式は未対応です: {name}", "静的メソッドの値");
                return ReadRuntime(Names.Clr(type), found[0], null, name, node);
        }
        var target = Expression(receiver);
        if (target.Type.IsDynamic || Named(target.Type)) return new Expr($"{Names.Ops}.Get({Convert(target, TypeRef.Any, node)}, {Literals.String(name)})", TypeRef.Any);
        if (target.Type.IsPrimitive)
        {
            // 組込みの値の受け手: プロパティ（[As3Property]。`length`）は静的クラスの `名前(受け手)`（plan §3 の契約 4）。
            // メソッドを値として読む式（`s.toString` ほか）は、受け手に束縛した関数値（AsOps.Get が同じ静的メソッドを束縛する）。
            if (!PrimitiveProperty(target.Type, name)) return new Expr($"{Names.Ops}.Get({Convert(target, TypeRef.Any, node)}, {Literals.String(name)})", TypeRef.Any);
            var (callable, host) = Primitive(target.Type, name, 0, node, property: true);
            return new Expr($"{Names.Clr(host)}.@{name}({Arguments(callable, Array.Empty<AstNode>(), null, PrimitiveReceiver(target, callable, node))})", TypeRef.FromClr(callable.ReturnType));
        }
        if (target.Type.Kind == Kind.Void) throw Error(node, UnsupportedExpression, "戻りのない呼出しの値の使用は未対応です。", "void の値");
        return ReadMember(target, FindMember(target.Type, name), name, node);
    }

    // 宣言のない名前を自分で受ける型（IAsNamed: XML・XMLList）の受け手。メンバーの読取りと書込みは、型の決まる受け手でも動的な解決
    // （AsOps.Get・Set）へ回す: 宣言のメソッドと同じ名前でも E4X の [[Get]]・[[Put]] が先で（avmplus core/Toplevel.cpp getproperty
    // :627-634・setproperty_b :743-751）、宣言のない名前は子の要素の名前。呼出しは宣言のメソッドが先（core/instr.cpp callprop_b
    // :28-29）なので、型の宣言から決める（CallMember）。原作の XML の受け手は全部が動的な値（型 XML は使わない引数 1 つだけ）。
    private static bool Named(TypeRef type) => type.Clr is { } clr && typeof(IAsNamed).IsAssignableFrom(clr);

    // 受け手の型から決まったメンバーの読取り。メソッドは、受け手に束縛した関数値（メソッドクロージャ）。
    private Expr ReadMember(Expr target, Member? member, string name, AstNode node)
    {
        switch (member)
        {
            case InputField field: return new Expr($"{target.Code}.@{name}", field.Field.Type);
            case InputMethod: return new Expr($"{Names.Runtime}.AsFunction.Bind({target.Code}, {Literals.String(name)})", TypeRef.Function);
            case RuntimeMember { Members: [FieldInfo or PropertyInfo] } runtime: return ReadRuntime(target.Code, runtime.Members[0], runtime.Element, name, node);
            case RuntimeMember: return new Expr($"{Names.Runtime}.AsFunction.Bind({target.Code}, {Literals.String(name)})", TypeRef.Function);
            case DynamicName: return new Expr($"{Names.Ops}.Get({target.Code}, {Literals.String(name)})", TypeRef.Any);
            // `constructor` は実行時の型のクラスの値（AsOps.Get が返す）。
            default: return name == "constructor" ? new Expr($"{Names.Ops}.Get({target.Code}, \"constructor\")", TypeRef.Any) : throw Missing(node, target.Type, name);
        }
    }

    private Expr ReadRuntime(string receiver, MemberInfo member, TypeRef? element, string name, AstNode node)
    {
        if (member is PropertyInfo { GetMethod: not { IsPublic: true } })
            throw Error(node, WriteOnly, $"書込み専用のメンバーは読み取れません: {name}", $"{RuntimeApi.As3Name(member.DeclaringType!)}.{name}");
        var type = member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member).FieldType;
        return new Expr($"{receiver}.@{name}", TypeRef.FromClr(type, element));
    }

    // 正規表現リテラル（設計 §4.6）: Runtime の RegExp の構築。パターンは AST の value（区切りの `/` を含まない原文のまま）、フラグは
    // frontend が足した regexFlags（フラグなしは空文字列）。
    private Expr RegexLiteral(AstNode node)
    {
        InFilter(node, "RegExp");
        if (!node.Data.TryGetProperty("regexFlags", out _)) throw Error(node, AstShape, "未対応のAST形状: LiteralRegexID（期待: regexFlags。原文を再解析してください）", "LiteralRegexID");
        var type = model.Api.Find("RegExp") ?? throw Error(node, UnregisteredType, "Runtime に無い型です: RegExp", "RegExp");
        if (type.GetConstructor(new[] { typeof(string), typeof(string) }) == null)
            throw Error(node, UnregisteredConstructor, "Runtime に、この引数の数で呼べるものがありません: RegExp（引数 2 個）", "RegExp/2");
        return new Expr($"new {Names.Clr(type)}({Literals.String(node.Text("value"))}, {Literals.String(node.Text("regexFlags"))})", TypeRef.FromClr(type), Statement: true);
    }

    // 組込みの値（String・数値・Boolean）の受け手のメンバー。静的クラス AsString・AsNumber・AsBoolean の、受け手を最初の引数に取るメソッド。
    // property が真ならプロパティ（[As3Property] の付いたもの）、偽ならメソッド（印のないもの）だけを候補にする。
    private (RuntimeApi.Callable Callable, Type Host) Primitive(TypeRef type, string name, int count, AstNode node, bool property = false)
    {
        var (host, as3) = PrimitiveHost(type);
        var candidates = host == null ? Array.Empty<MethodBase>()
            : RuntimeApi.Static(host, name).OfType<MethodBase>().Where(m => RuntimeApi.IsProperty(m) == property).ToArray();
        var callable = RuntimeApi.Select(candidates, count, receiver: true, out bool ambiguous);
        if (ambiguous) throw Error(node, AmbiguousMember, $"Runtime の同じ名前のメンバーから選べません: {as3}.{name}", $"{as3}.{name}");
        return callable != null ? (callable, host!) : throw Error(node, UnregisteredMember, $"Runtime に無いメンバーです: {as3}.{name}（引数 {count} 個）", $"{as3}.{name}");
    }

    private (Type? Host, string As3) PrimitiveHost(TypeRef type)
    {
        var (hostName, as3) = type.Kind switch { Kind.String => ("AsString", "String"), Kind.Boolean => ("AsBoolean", "Boolean"), _ => ("AsNumber", "Number") };
        return (model.Api.Host(hostName), as3);
    }

    // 組込みの値の受け手の名前が、メソッド（印のない静的メソッド）でなければ真（プロパティか、Runtime に無い名前。無い名前は Primitive が診断する）。
    private bool PrimitiveProperty(TypeRef type, string name) =>
        PrimitiveHost(type).Host is not { } host || !RuntimeApi.Static(host, name).OfType<MethodBase>().Any(m => !RuntimeApi.IsProperty(m));

    // 受け手を、静的メソッドの最初の引数（環境の次）の型へ変換した式。
    private string PrimitiveReceiver(Expr target, RuntimeApi.Callable callable, AstNode node)
    {
        var parameters = callable.Method.GetParameters();
        return Convert(target, TypeRef.FromClr(parameters[callable.Environment ? 1 : 0].ParameterType), node);
    }

    private Expr IndexRead(Expr target, Expr key, AstNode node)
    {
        if (target.Type.Kind == Kind.Vector && key.Type.IsNumeric)
            return new Expr($"{target.Code}[{(key.Type.Kind == Kind.Int ? key.Code : Convert(key, TypeRef.Number, node))}]", target.Type.Element!);
        if (target.Type.Kind == Kind.Array && key.Type.Kind == Kind.Int) return new Expr($"{target.Code}[{key.Code}]", TypeRef.Any);
        return new Expr($"{Names.Ops}.GetIndex({Convert(target, TypeRef.Any, node)}, {Convert(key, TypeRef.Any, node)})", TypeRef.Any);
    }

    // ---- 代入の対象
    private Place Target(AstNode node, bool update)
    {
        switch (node.Id)
        {
            case "IdentifierID":
                if (node.Name == "this") break;
                if (Lookup(node.Name) is { } local) return new Slot(local.Code, local.Code, local.Type, true);
                InFilter(node, node.Name);
                // 読取り（Identifier）と同じ順: 自クラスと基底のメンバー → 型・最上位の名前 → 解決できなかった基底の名前・一覧の名前（設計 §4.7）。
                // 型・最上位の名前への代入は、AS3 のコンパイラーが受けない形で原作に 0 件なので、一覧に同じ名前があっても診断。
                var own = ScopeMember(node.Name);
                if (own is not (null or DynamicName)) return MemberPlace(new Expr("this", ThisType, Simple: true), own, node.Name, node, update);
                if (node.Name is "undefined" or "NaN" or "Infinity" || model.ResolveType(cls, node.Name) != null || Global(node.Name).Length > 0)
                    throw Error(node, AssignmentTarget, $"型・最上位の名前へは代入できません: {node.Name}", node.Name);
                return own != null ? MemberPlace(new Expr("this", ThisType, Simple: true), own, node.Name, node, update)
                    : Lex(node.Name) ? new LexName(node.Name)
                    : throw Unresolved(node, node.Name, assigned: true);
            case "MemberAccessExpressionID":
                Require(node, 2);
                var (receiver, member) = (node.Children[0], node.Children[1]);
                if (member.Id != "IdentifierID") break;
                var name = member.Name;
                switch (StaticReceiver(receiver))
                {
                    case ClassDecl declaration: throw StaticInput(node, declaration, name);
                    case Type type:
                        if (EnvironmentReceiver(type, name) is { } owner)
                            return MemberPlace(owner, FindMember(owner.Type, name) ?? throw Missing(node, owner.Type, name), name, node, update);
                        var found = RuntimeApi.Static(type, name);
                        if (found.Length == 0) throw Error(node, UnregisteredMember, $"Runtime に無い静的メンバーです: {RuntimeApi.As3Name(type)}.{name}", $"{RuntimeApi.As3Name(type)}.{name}");
                        return RuntimePlace(Names.Clr(type), Names.Clr(type), found, null, name, node);
                }
                var target = Expression(receiver);
                // 動的な受け手と、組込みの値の受け手（メンバーを作れない。Runtime が ReferenceError にする）、XML・XMLList の受け手（Named）。
                if (target.Type.IsDynamic || target.Type.IsPrimitive || Named(target.Type)) return new DynamicMember(Convert(target, TypeRef.Any, node), name);
                return MemberPlace(target, FindMember(target.Type, name) ?? throw Missing(node, target.Type, name), name, node, update);
            case "ArrayIndexExpressionID":
                Require(node, 2);
                var container = Expression(node.Children[0]);
                var key = Expression(node.Children[1]);
                bool vector = container.Type.Kind == Kind.Vector && key.Type.IsNumeric;
                if (!vector && !(container.Type.Kind == Kind.Array && key.Type.Kind == Kind.Int))
                    return new DynamicIndex(Convert(container, TypeRef.Any, node), Convert(key, TypeRef.Any, node));
                // 複合代入では、受け手と添字を1回だけ評価する（副作用のありうる式は一時変数へ置く）。
                var index = key.Type.Kind == Kind.Int ? key : new Expr(Convert(key, TypeRef.Number, node), TypeRef.Number, Simple: key.Simple);
                var (containerWrite, containerRead) = Hold(container, update);
                var (indexWrite, indexRead) = Hold(index, update);
                return new Slot($"{containerWrite}[{indexWrite}]", $"{containerRead}[{indexRead}]", vector ? container.Type.Element! : TypeRef.Any, false,
                    Receiver: containerRead, Key: Convert(new Expr(indexRead, index.Type), TypeRef.Any, node));
        }
        throw Error(node, AssignmentTarget, "代入できる左辺が必要です。", node.Id);
    }

    // 複合代入の受け手・添字。副作用のありうる式は、最初の評価で一時変数へ置き、読取りは一時変数から行う。
    private (string Write, string Read) Hold(Expr value, bool update)
    {
        if (!update || value.Simple) return (value.Code, value.Code);
        var temporary = Temp(value.Type);
        return ($"({temporary} = {value.Code})", temporary);
    }

    private Place MemberPlace(Expr target, Member member, string name, AstNode node, bool update)
    {
        switch (member)
        {
            case InputField field:
                var (write, read) = Hold(target, update);
                return new Slot($"{write}.@{name}", $"{read}.@{name}", field.Field.Type, true, Receiver: read, Name: name);
            case RuntimeMember runtime:
                var (runtimeWrite, runtimeRead) = Hold(target, update);
                return RuntimePlace(runtimeWrite, runtimeRead, runtime.Members, runtime.Element, name, node);
            case DynamicName:
                return new DynamicMember(target.Code, name);
            default:
                throw Error(node, AssignmentTarget, $"メソッドへは代入できません: {name}", name);
        }
    }

    private Place RuntimePlace(string write, string read, MemberInfo[] members, TypeRef? element, string name, AstNode node)
    {
        var owner = RuntimeApi.As3Name(members[0].DeclaringType!);
        switch (members)
        {
            case [FieldInfo field] when !field.IsInitOnly && !field.IsLiteral:
                return new Slot($"{write}.@{name}", $"{read}.@{name}", TypeRef.FromClr(field.FieldType, element), true, Receiver: field.IsStatic ? null : read, Name: name);
            case [PropertyInfo { SetMethod.IsPublic: true } property]:
                return new Slot($"{write}.@{name}", $"{read}.@{name}", TypeRef.FromClr(property.PropertyType, element), false,
                    Receiver: property.SetMethod.IsStatic ? null : read, Name: name);
            case [FieldInfo or PropertyInfo]:
                throw Error(node, ReadOnly, $"読取り専用のメンバーへは代入できません: {owner}.{name}", $"{owner}.{name}");
            default:
                throw Error(node, AssignmentTarget, $"メソッドへは代入できません: {name}", name);
        }
    }

    // 代入（`=`）。式の値は、格納先の型へ変換する前の右辺の値（AS3 の演算子の定義と、Royale の ABCGeneratingReducer の dup の位置。設計 §4.3）。
    private Expr Store(Place place, Expr value, AstNode node, bool used)
    {
        switch (place)
        {
            case DynamicMember member:
                return new Expr($"{Names.Ops}.Set({member.Receiver}, {Literals.String(member.Name)}, {Convert(value, TypeRef.Any, node)})", TypeRef.Any, Statement: true);
            case DynamicIndex index:
                return new Expr($"{Names.Ops}.SetIndex({index.Receiver}, {index.Key}, {Convert(value, TypeRef.Any, node)})", TypeRef.Any, Statement: true);
            case LexName lex:
                return new Expr($"{Names.Ops}.SetLex({ScriptGlobal}, {Literals.String(lex.Name)}, {Convert(value, TypeRef.Any, node)})", TypeRef.Any, Statement: true);
        }
        var slot = (Slot)place;
        var stored = Convert(value, slot.Type, node);
        if (!used) return new Expr($"{slot.Write} = {stored}", slot.Type, Statement: true);
        // 動的な値（`*`）の格納先: 格納は値を変えない（箱に入れるだけ）ので、C# の代入式の値が右辺の値。式の型も動的な値にする
        // （FFDec は `x = 式; x.名前 = …` を `(x = 式).名前 = …` にまとめる。x が `*` なら、メンバーは実行時の型で解決する）。
        if (slot.Type.Kind == Kind.Any) return new Expr($"({slot.Write} = {stored})", TypeRef.Any);
        // 変換が何もせず、右辺の型が格納先の型と同じなら、C# の代入式の値と型がそのまま右辺のもの。型が違うとき（派生の実体を基底の型の
        // 格納先へ入れる・null を入れる）は、C# の代入式の型が格納先の型になるので、下の一時変数の形で右辺の型の値を返す。
        if (stored == value.Code && value.Type == slot.Type) return new Expr($"({slot.Write} = {stored})", slot.Type);
        var type = value.Type.Kind == Kind.Null || value.IsUndefined ? TypeRef.Any : value.Type;
        var temporary = Temp(type);
        return new Expr($"(({slot.Write} = {Convert(new Expr($"({temporary} = {Convert(value, type, node)})", type), slot.Type, node)}), {temporary}).Item2", type);
    }

    // 複合代入。受け手と添字を1回だけ評価し、旧値の読取り → 右辺 → 演算 → 書戻しの順。式の値は、格納先の型へ変換する前の演算の結果。
    private Expr Compound(AstNode node, string operation, bool used)
    {
        var place = Target(node.Children[0], update: true);
        // 宣言のない裸の名前: 旧値の読取り（getlex。無ければ #1065）→ 右辺 → 演算 → 代入（ABC の findproperty・getlex・setproperty の順）。
        if (place is LexName lex)
            return Store(lex, Binary(operation, new Expr($"{Names.Ops}.GetLex({ScriptGlobal}, {Literals.String(lex.Name)})", TypeRef.Any), Expression(node.Children[1]), node), node, used);
        if (place is not Slot slot)
        {
            // 動的な受け手: 旧値を受け取って右辺を評価し、新しい値を返す関数を渡す。
            var old = "__as3_o" + _unique++;
            var next = Convert(Binary(operation, new Expr(old, TypeRef.Any), Expression(node.Children[1]), node), TypeRef.Any, node);
            return place is DynamicMember member
                ? new Expr($"{Names.Ops}.UpdateMember({member.Receiver}, {Literals.String(member.Name)}, {old} => {next})", TypeRef.Any, Statement: true)
                : new Expr($"{Names.Ops}.UpdateIndex({((DynamicIndex)place).Receiver}, {((DynamicIndex)place).Key}, {old} => {next})", TypeRef.Any, Statement: true);
        }
        var result = Binary(operation, new Expr(slot.Read, slot.Type), Expression(node.Children[1]), node);
        return Store(slot, result, node, used);
    }

    // 増減。型の決まる数値は C# の増減（int・uint は 2^32 の剰余で回る。関数の本体は unchecked のブロックの中。式の値は、前置が
    // 格納した値・後置が旧値）。動的な値は AsOps の補助（旧値の ToNumber に ±1）。
    private Expr Increment(AstNode node, bool used)
    {
        bool postfix = node.Id is "Op_PostIncrID" or "Op_PostDecrID";
        bool up = node.Id is "Op_PreIncrID" or "Op_PostIncrID";
        var tail = $"{(up ? "1d" : "-1d")}, {(postfix ? "true" : "false")})";
        var place = Target(node.Children[0], update: false);
        switch (place)
        {
            case DynamicMember member:
                return new Expr($"{Names.Ops}.IncrementMember({member.Receiver}, {Literals.String(member.Name)}, {tail}", TypeRef.Any, Statement: true);
            case DynamicIndex index:
                return new Expr($"{Names.Ops}.IncrementIndex({index.Receiver}, {index.Key}, {tail}", TypeRef.Any, Statement: true);
            case LexName:
                throw Error(node, UnsupportedExpression, "宣言のない裸の名前の増減は未対応です。", "宣言のない名前の増減");
        }
        var slot = (Slot)place;
        var symbol = up ? "++" : "--";
        if (slot.Type.IsNumeric)
        {
            // 値として使う前置の増減（設計 §4.3）: C# の `++x` の値は格納した値。格納の変換が値を変えない Number の格納先だけを受理する。
            // int・uint の格納先は、式の値の根拠が割れる（ES3 11.4.4・11.4.5 は格納の前の値。Royale 0.9.12 は、int のローカルが格納した値、
            // uint のローカル・メンバー・添字が格納の前の値）。原作に 0 件（前置の増減は全部が文）で、原作の SWF の命令で確かめられない。
            if (used && !postfix && slot.Type.Kind != Kind.Number)
                throw Error(node, UnsupportedExpression, $"値として使う {slot.Type} の前置の増減は未対応です。", "整数の前置の増減の値");
            var code = postfix ? slot.Write + symbol : symbol + slot.Write;
            return used ? new Expr($"({code})", slot.Type) : new Expr(code, slot.Type, Statement: true);
        }
        if (slot.Type.Kind != Kind.Any) throw Error(node, UnsupportedExpression, $"数値でない型（{slot.Type}）の増減は未対応です。", "数値でない型の増減");
        if (slot.Ref) return new Expr($"{Names.Ops}.Increment(ref {slot.Write}, {tail}", TypeRef.Any, Statement: true);
        if (slot.Key != null) return new Expr($"{Names.Ops}.IncrementIndex({slot.Receiver}, {slot.Key}, {tail}", TypeRef.Any, Statement: true);
        if (slot.Receiver != null) return new Expr($"{Names.Ops}.IncrementMember({slot.Receiver}, {Literals.String(slot.Name!)}, {tail}", TypeRef.Any, Statement: true);
        throw Error(node, UnsupportedExpression, "静的なプロパティの動的な値の増減は未対応です。", "静的なプロパティの増減");
    }

    // ---- 呼出し・構築
    private string Dynamic(AstNode[] args) => string.Concat(args.Select(arg => ", " + Convert(Expression(arg), TypeRef.Any, arg)));

    // Runtime のメソッド・コンストラクターの引数。環境（最初の引数が FlashEnvironment）と、組込みの値の受け手を前に置く。
    private string Arguments(RuntimeApi.Callable callable, AstNode[] args, TypeRef? element, string? receiver)
    {
        var list = new List<string>();
        if (callable.Environment) list.Add(Env);
        if (receiver != null) list.Add(receiver);
        int fixedCount = callable.Parameters.Length - (callable.Expanded ? 1 : 0);
        for (int i = 0; i < args.Length; i++)
        {
            var parameter = i < fixedCount ? callable.Parameters[i].ParameterType : callable.Parameters[^1].ParameterType.GetElementType()!;
            list.Add(Convert(Expression(args[i]), TypeRef.FromClr(parameter, element), args[i]));
        }
        return string.Join(", ", list);
    }

    private string InputArguments(MethodDecl? method, AstNode[] args, AstNode node, string name)
    {
        var parameters = method?.Parameters ?? Array.Empty<ParamDecl>();
        CheckCount(node, name, args.Length, method?.Required ?? 0, parameters.Count);
        return string.Join(", ", args.Select((arg, i) => Convert(Expression(arg), parameters[i].Type, arg)));
    }

    private RuntimeApi.Callable Select(IEnumerable<MemberInfo> members, int count, AstNode node, string description, DiagnosticCode missing)
    {
        var callable = RuntimeApi.Select(members.OfType<MethodBase>(), count, receiver: false, out bool ambiguous);
        if (ambiguous) throw Error(node, AmbiguousMember, $"Runtime の同じ名前のメンバーから選べません: {description}（引数 {count} 個）", description);
        return callable ?? throw Error(node, missing, $"Runtime に、この引数の数で呼べるものがありません: {description}（引数 {count} 個）", $"{description}/{count}");
    }

    private Expr Call(AstNode node)
    {
        var callee = node.At("calleeIndex") ?? throw Error(node, AstShape, "未対応のAST形状: FunctionCallID", node.Id);
        var args = node.At("argumentsIndex")?.Children ?? throw Error(node, AstShape, "未対応のAST形状: FunctionCallID", node.Id);
        if (node.Flag("newExpression")) return New(node, callee, args);
        switch (callee.Id)
        {
            case "SuperID":
                if (!_function.Constructor || _function.Lambda) throw Error(node, SuperCall, "super() はコンストラクターの本体だけ対応します。");
                var call = Capture(() => BaseConstruct(node, args)).Trim();
                return new Expr(call.TrimEnd(';'), TypeRef.Void, Statement: call.Length > 0);
            case "TypedExpressionID":
                // 変換 `Vector.<T>(x)`（設計 §4.6）。配列リテラルからは要素を並べて作る。
                InFilter(callee, callee.Name);
                var vector = model.ParseType(cls, callee, callee.Name);
                if (vector.Kind != Kind.Vector || args.Length != 1) throw Error(node, AstShape, $"未対応の型適用の呼出しです: {callee.Name}", callee.Name);
                if (args[0] is { Id: "ArrayLiteralID", Children: [{ Id: "ContainerID" } list] })
                    return new Expr($"{vector.CSharp}.Of({string.Join(", ", list.Children.Select(e => Convert(Expression(e), vector.Element!, e)))})", vector, Statement: true);
                return new Expr($"{vector.CSharp}.From({Convert(Expression(args[0]), TypeRef.Any, node)})", vector, Statement: true);
            case "IdentifierID": return CallName(node, callee, args);
            case "MemberAccessExpressionID": return CallMember(node, callee, args);
            case "ArrayIndexExpressionID":
                // `x[k](引数)` は x を受け手にして呼ぶ（設計 §4.4・§4.5 の匿名関数の this）。
                Syntax.Require(_file, callee, callee.Id, 2);
                return new Expr($"{Names.Ops}.CallIndex({Convert(Expression(callee.Children[0]), TypeRef.Any, callee)}, {Convert(Expression(callee.Children[1]), TypeRef.Any, callee)}{Dynamic(args)})",
                    TypeRef.Any, Statement: true);
            default:
                return new Expr($"{Names.Ops}.Invoke({Convert(Expression(callee), TypeRef.Any, callee)}{Dynamic(args)})", TypeRef.Any, Statement: true);
        }
    }

    // 裸の名前の呼出し。
    private Expr CallName(AstNode node, AstNode callee, AstNode[] args)
    {
        var name = callee.Name;
        // ローカルの関数値は、受け手なしで呼ぶ。
        if (Lookup(name) is { } local) return new Expr($"{Names.Ops}.Invoke({Convert(new Expr(local.Code, local.Type), TypeRef.Any, callee)}{Dynamic(args)})", TypeRef.Any, Statement: true);
        InFilter(callee, name);
        var member = ScopeMember(name);
        if (member is not (null or DynamicName)) return CallOn(new Expr("this", ThisType, Simple: true), member, name, node, args);
        // 変換の関数（設計 §4.3 の変換）。String(x) は ToString（null は "null"）で、宣言型 String への格納（null のまま）と違う。
        if (name is "int" or "uint" or "Number" or "Boolean" or "String")
        {
            if (args.Length != 1) throw Error(node, ArgumentCount, $"変換の関数は引数1個だけ対応します: {name}", name);
            var value = Expression(args[0]);
            if (name == "String")
                return value.Text ? value : new Expr(value.Type.IsPrimitive && value.Type.Kind != Kind.String && value.Number == null
                    ? $"{Names.Ops}.ToString({value.Code})" : $"{Names.Ops}.ToString({Convert(value, TypeRef.Any, node)})", TypeRef.String, Text: true);
            var type = name switch { "int" => TypeRef.Int, "uint" => TypeRef.UInt, "Number" => TypeRef.Number, _ => TypeRef.Boolean };
            return new Expr($"({Convert(value, type, node)})", type);
        }
        switch (model.ResolveType(cls, name))
        {
            // クラス名の呼出しは型の変換（その型の実体でなければ TypeError #1034。null はそのまま）。
            case ClassDecl declaration:
                if (args.Length != 1) throw Error(node, ArgumentCount, $"型の変換は引数1個だけ対応します: {name}", name);
                return new Expr($"({Convert(Expression(args[0]), TypeRef.Of(declaration), node)})", TypeRef.Of(declaration));
            case Type type:
                // 最上位の型（Array・Date・XML・Error ほか）の呼出しは、型ごとに意味が違う。原作に無いので規則を置かない。
                var qualified = type.GetCustomAttribute<As3PackageAttribute>(false);
                if (args.Length != 1 || qualified == null || qualified.Package.Length == 0 || type.IsGenericTypeDefinition || type.IsAbstract && type.IsSealed)
                    throw Error(node, ClassCast, $"この型の名前の呼出し（変換）は未対応です: {name}", name);
                return new Expr($"({Convert(Expression(args[0]), TypeRef.FromClr(type), node)})", TypeRef.FromClr(type));
        }
        if (Global(name) is { Length: > 0 } global)
        {
            var callable = Select(global, args.Length, node, name, UnregisteredMember);
            return new Expr($"{Names.Clr(callable.Method.DeclaringType!)}.@{name}({Arguments(callable, args, null, null)})", TypeRef.FromClr(callable.ReturnType), Statement: true);
        }
        if (member is DynamicName) return new Expr($"{Names.Ops}.Call(this, {Literals.String(name)}{Dynamic(args)})", TypeRef.Any, Statement: true);
        // 宣言のない裸の名前の呼出し（ABC では受け手がグローバルオブジェクト）は、原作に 0 件で規則を置いていない（設計 §4.7）。
        if (scriptGlobals.Contains(name)) throw Error(callee, UnsupportedExpression, $"宣言のない裸の名前の呼出しは未対応です: {name}", "宣言のない名前の呼出し");
        throw Unresolved(callee, name);
    }

    // `受け手.名前(引数)`。
    private Expr CallMember(AstNode node, AstNode callee, AstNode[] args)
    {
        Syntax.Require(_file, callee, callee.Id, 2);
        var (receiver, member) = (callee.Children[0], callee.Children[1]);
        if (receiver.Id == "SuperID") throw Error(node, SuperCall, "super.メソッド() の呼出しは未対応です。", member.Name);
        if (member.Id != "IdentifierID") throw Error(callee, AstShape, $"メンバー名が識別子でないメンバーアクセスは未対応です: {member.Id}", member.Id);
        var name = member.Name;
        switch (StaticReceiver(receiver))
        {
            case ClassDecl declaration: throw StaticInput(node, declaration, name);
            case Type type:
                if (EnvironmentReceiver(type, name) is { } owner) return CallOn(owner, FindMember(owner.Type, name) ?? throw Missing(node, owner.Type, name), name, node, args);
                var description = $"{RuntimeApi.As3Name(type)}.{name}";
                var found = RuntimeApi.Static(type, name);
                if (found.Length == 0) throw Error(node, UnregisteredMember, $"Runtime に無い静的メンバーです: {description}", description);
                if (found[0] is not MethodInfo) throw Error(node, UnsupportedExpression, $"静的なフィールド・プロパティの値の呼出しは未対応です: {description}", "静的な関数値の呼出し");
                var callable = Select(found, args.Length, node, description, UnregisteredMember);
                return new Expr($"{Names.Clr(type)}.@{name}({Arguments(callable, args, null, null)})", TypeRef.FromClr(callable.ReturnType), Statement: true);
        }
        var target = Expression(receiver);
        if (target.Type.IsDynamic)
            return new Expr($"{Names.Ops}.Call({Convert(target, TypeRef.Any, node)}, {Literals.String(name)}{Dynamic(args)})", TypeRef.Any, Statement: true);
        if (target.Type.IsPrimitive)
        {
            var (callable, host) = Primitive(target.Type, name, args.Length, node);
            return new Expr($"{Names.Clr(host)}.@{name}({Arguments(callable, args, null, PrimitiveReceiver(target, callable, node))})", TypeRef.FromClr(callable.ReturnType), Statement: true);
        }
        if (target.Type.Kind == Kind.Void) throw Error(node, UnsupportedExpression, "戻りのない呼出しの値の使用は未対応です。", "void の値");
        return CallOn(target, FindMember(target.Type, name) ?? throw Missing(node, target.Type, name), name, node, args);
    }

    // 受け手の型から決まったメンバーの呼出し。フィールド・プロパティに入った関数値は、受け手を this にして呼ぶ（AsOps.Call）。
    private Expr CallOn(Expr target, Member member, string name, AstNode node, AstNode[] args)
    {
        switch (member)
        {
            case InputMethod method:
                return new Expr($"{target.Code}.@{name}({InputArguments(method.Method, args, node, name)})", method.Method.Return, Statement: true);
            case RuntimeMember { Members: [MethodInfo, ..] } runtime:
                var callable = Select(runtime.Members, args.Length, node, $"{RuntimeApi.As3Name(runtime.Owner)}.{name}", UnregisteredMember);
                return new Expr($"{target.Code}.@{name}({Arguments(callable, args, runtime.Element, null)})", TypeRef.FromClr(callable.ReturnType, runtime.Element), Statement: true);
            default:
                return new Expr($"{Names.Ops}.Call({target.Code}, {Literals.String(name)}{Dynamic(args)})", TypeRef.Any, Statement: true);
        }
    }

    private Expr New(AstNode node, AstNode callee, AstNode[] args)
    {
        if (callee.Id == "TypedExpressionID")
        {
            InFilter(callee, callee.Name);
            var vector = model.ParseType(cls, callee, callee.Name);
            if (vector.Kind != Kind.Vector) throw Error(node, AstShape, $"未対応の型適用の構築です: {callee.Name}", callee.Name);
            var constructor = Select(RuntimeApi.Constructors(typeof(AsVector<>)), args.Length, node, "Vector", UnregisteredConstructor);
            return new Expr($"new {vector.CSharp}({Arguments(constructor, args, vector.Element, null)})", vector, Statement: true);
        }
        if (callee.Id == "IdentifierID" && Lookup(callee.Name) == null) InFilter(callee, callee.Name);
        if (callee.Id == "IdentifierID")
            switch (TypeName(callee.Name))
            {
                case ClassDecl declaration:
                    var inputs = InputArguments(declaration.Constructor, args, node, declaration.Name);
                    return new Expr($"{Names.Generated(declaration.Name)}.__as3_new_{declaration.Name}({Env}{(inputs.Length == 0 ? "" : ", " + inputs)})", TypeRef.Of(declaration), Statement: true);
                case Type type:
                    if (type.IsGenericTypeDefinition || type.IsAbstract) throw Error(node, UnregisteredConstructor, $"構築できない型です: {callee.Name}", callee.Name);
                    var constructor = Select(RuntimeApi.Constructors(type), args.Length, node, RuntimeApi.As3Name(type), UnregisteredConstructor);
                    return new Expr($"new {Names.Clr(type)}({Arguments(constructor, args, null, null)})", TypeRef.FromClr(type), Statement: true);
                case null when Lookup(callee.Name) == null && FindMember(ThisType, callee.Name) is null or DynamicName:
                    throw Error(node, UnregisteredType, $"Runtime に無い型です: {callee.Name}", callee.Name);
            }
        // クラスの値からの構築（原作には 0 件。設計 §4.4）。
        return new Expr($"{Names.Ops}.Construct({Convert(Expression(callee), TypeRef.Any, callee)}, {Env}{Dynamic(args)})", TypeRef.Any, Statement: true);
    }

    // ---- 匿名関数（設計 §4.5）。C# のラムダを包んだ AsFunction。本体は (受け手, 引数) を受け取る。
    private Expr Lambda(AstNode node)
    {
        var function = node.Children is [{ Id: "FunctionID" } only] ? only : throw Error(node, AstShape, "未対応のAST形状: AnonymousFunctionID", node.Id);
        if (_filter != null) throw Error(node, UnsupportedExpression, "フィルターの述語の中の匿名関数は未対応です。", "フィルターの中の匿名関数");
        var declaration = model.Method(cls, function, isPrivate: true);
        int number = _unique++;
        var (receiver, arguments) = ($"__as3_this{number}", $"__as3_args{number}");
        var outer = _function;
        var savedIndent = _indent;
        _function = new FunctionContext(outer, declaration.Return, false, $"__as3_f{number}_", receiver);
        try
        {
            var block = function.At("bodyIndex")!;
            _indent++;
            var parameters = Capture(() =>
            {
                Line($"{Names.Runtime}.AsFunction.CheckArguments({arguments}, {declaration.Required}, {declaration.Parameters.Count});");
                for (int i = 0; i < declaration.Parameters.Count; i++)
                {
                    var parameter = declaration.Parameters[i];
                    var local = Declare(parameter.Node, parameter.Type);
                    var value = Convert(new Expr($"{arguments}[{i}]", TypeRef.Any), parameter.Type, parameter.Node);
                    Line($"{parameter.Type.CSharp} {local.Code} = {(parameter.Default == null ? value : $"{arguments}.Length > {i} ? {value} : {parameter.Default}")};");
                }
            });
            var body = Capture(() =>
            {
                Body(block);
                FinalReturn(block, function);
            });
            var declarations = Capture(Declarations);
            _indent--;
            var close = new string(' ', _indent * 4) + "})";
            return new Expr($"new {Names.Runtime}.AsFunction(({receiver}, {arguments}) =>\n{new string(' ', _indent * 4)}{{\n{parameters}{declarations}{body}{close}", TypeRef.Function);
        }
        finally
        {
            _function = outer;
            _indent = savedIndent;
        }
    }
}
