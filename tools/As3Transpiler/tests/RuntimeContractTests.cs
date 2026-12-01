using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 原作の使用の集計（docs/superpowers/references/2026-11-30-as3-usage-survey.json）と Runtime の宣言の突き合わせ（plan §4 Task 3 の
// 完了の基準）。集計にある Flash・組込みの型・メンバー・構築の引数の数・静的メンバー・最上位の関数が、plan §3 の契約の形で
// Runtime に全部あることを反射で確かめる。[As3Stub] のメンバーも「宣言されている」に数える。意味は確かめない（規則ごとのテストが確かめる）。
public sealed class RuntimeContractTests
{
    private static readonly Assembly Runtime = typeof(AsOps).Assembly;
    private static readonly Lazy<JsonElement> Survey = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tools/As3Transpiler/frontend/frontend.py"))) dir = dir.Parent;
        string root = dir?.FullName ?? throw new InvalidOperationException("作業ルートが見つかりません。");
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs/superpowers/references/2026-11-30-as3-usage-survey.json"))).RootElement;
    });

    // 型を持たない名前と、値の受け手を静的クラスへ回す型（契約 4）。
    private static readonly string[] NoType = ["*", "void"];
    private static readonly Dictionary<string, Type> PrimitiveHosts = new()
    {
        ["String"] = typeof(AsString), ["Number"] = typeof(AsNumber), ["int"] = typeof(AsNumber), ["uint"] = typeof(AsNumber), ["Boolean"] = typeof(AsBoolean),
    };

    private static Type? Resolve(string name, string package)
    {
        var found = Runtime.GetExportedTypes().Where(type => type.GetCustomAttribute<As3PackageAttribute>(false) is { } mark
            && mark.Package == package && (mark.Name ?? (type.IsGenericTypeDefinition ? type.Name[..type.Name.IndexOf('`')] : type.Name)) == name).ToArray();
        return found.Length == 1 ? found[0] : found.Length == 0 ? null : throw new InvalidOperationException($"AS3 の型 {package}.{name} に当たる Runtime の型が複数あります。");
    }

    // AS3 の引数（先頭の FlashEnvironment と、値の受け手の引数を除く）を count 個で呼べるか。
    private static bool Accepts(MethodBase method, int count, int skip = 0)
    {
        var parameters = method.GetParameters().Skip(skip).ToArray();
        if (parameters.Length > 0 && parameters[0].ParameterType == typeof(FlashEnvironment)) parameters = parameters[1..];
        bool rest = parameters.Length > 0 && parameters[^1].IsDefined(typeof(ParamArrayAttribute), false);
        int required = parameters.Count(p => !p.HasDefaultValue) - (rest ? 1 : 0);
        return count >= required && (rest || count <= parameters.Length);
    }

    private static IEnumerable<int> Counts(JsonElement usage) => usage.GetProperty("argCounts").EnumerateArray().Select(count => count.GetInt32());

    // 1つのメンバーの使われ方（読み・書き・呼出しと引数の数）が、型の公開メンバーで受けられるかを調べ、足りない点を返す。
    private static IEnumerable<string> Missing(Type type, string name, JsonElement usage, bool isStatic, string label, int skip = 0)
    {
        var members = type.GetMember(name, BindingFlags.Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance));
        if (members.Length == 0) return [$"{label}: 宣言がない"];
        var missing = new List<string>();
        var methods = members.OfType<MethodInfo>().ToArray();
        if (usage.GetProperty("call").GetInt32() > 0)
            foreach (int count in Counts(usage))
                if (!methods.Any(method => Accepts(method, count, skip))) missing.Add($"{label}: 引数 {count} 個の呼出しを受けるメソッドがない");
        if (usage.GetProperty("read").GetInt32() > 0 && !members.Any(member => member is FieldInfo or MethodInfo || member is PropertyInfo { GetMethod.IsPublic: true }))
            missing.Add($"{label}: 読めない");
        if (usage.TryGetProperty("write", out var write) && write.GetInt32() > 0
            && !members.Any(member => member is FieldInfo { IsInitOnly: false, IsLiteral: false } || member is PropertyInfo { SetMethod.IsPublic: true }))
            missing.Add($"{label}: 書けない");
        return missing;
    }

    [Fact]
    public void 集計にある型とメンバーと構築と静的メンバーはすべてRuntimeに宣言されている()
    {
        var missing = new List<string>();
        foreach (var entry in Survey.Value.GetProperty("types").EnumerateObject())
        {
            string name = entry.Name, package = entry.Value.GetProperty("package").GetString()!;
            if (NoType.Contains(name)) continue;
            bool primitive = PrimitiveHosts.TryGetValue(name, out var host);
            var type = primitive ? host! : Resolve(name, package);
            if (type is null) { missing.Add($"{package}.{name}: 型がない"); continue; }

            // インスタンスメンバー。値の受け手（String・数値・Boolean）は、静的な `名前(受け手, 引数…)`。
            foreach (var member in entry.Value.GetProperty("instance").EnumerateObject())
                missing.AddRange(Missing(type, member.Name, member.Value, isStatic: primitive, $"{name}.{member.Name}", skip: primitive ? 1 : 0));

            // 静的メンバー。型にあるか、プレイヤー単位の状態を持つ型（Mouse ほか）は FlashEnvironment の同名のプロパティの実体にある。
            foreach (var member in entry.Value.GetProperty("static").EnumerateObject())
            {
                var onType = Missing(type, member.Name, member.Value, isStatic: true, $"{name}.{member.Name}（静的）").ToArray();
                bool viaEnvironment = typeof(FlashEnvironment).GetProperty(type.Name) is { GetMethod.IsPublic: true } property && property.PropertyType == type;
                if (onType.Length > 0 && viaEnvironment) onType = Missing(type, member.Name, member.Value, isStatic: false, $"{name}.{member.Name}（環境の実体）").ToArray();
                missing.AddRange(onType);
            }

            // 直接の new（公開のコンストラクター。環境が要るなら最初の引数）。
            foreach (var constructor in entry.Value.GetProperty("constructors").EnumerateObject())
                if (!type.GetConstructors().Any(c => Accepts(c, int.Parse(constructor.Name))))
                    missing.Add($"new {name}: 引数 {constructor.Name} 個の公開のコンストラクターがない");

            // dynamic な型（契約 9: 宣言のない名前を実体ごとの表で持つ）。次の2つは AS3 では dynamic だが、表を持たせていない。
            //  - Function: 原作は関数の値へ名前を足さない（集計の追加の名前が 0）。型は Core の AsFunction。
            //  - XML: 宣言のない名前は子の要素の検索（E4X）で、追加の名前の表ではない。表を持たせると、未実装の E4X が undefined を
            //    返して気付けなくなる。XML・XMLList は、宣言のない名前を IAsNamed で受ける（設計 §4.4・§4.6）。
            if (entry.Value.GetProperty("dynamic").GetBoolean() && name is not ("Function" or "XML") && !type.IsDefined(typeof(As3DynamicAttribute), true))
                missing.Add($"{name}: [As3Dynamic] がない");

            // 原作が継承する型（契約 6・7）: 公開の __as3_environment、派生から呼べる割当て専用の T(FlashEnvironment)、
            // 構築の本体 __as3_construct_<AS3 の名前>(super の引数)。
            if (entry.Value.GetProperty("extendedBy").EnumerateObject().Any())
            {
                if (type.GetProperty("__as3_environment") is not { GetMethod.IsPublic: true } environment || environment.PropertyType != typeof(FlashEnvironment))
                    missing.Add($"{name}: 公開の __as3_environment がない");
                var allocator = type.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, [typeof(FlashEnvironment)]);
                if (allocator is null || !(allocator.IsPublic || allocator.IsFamily)) missing.Add($"{name}: 派生から呼べる {name}(FlashEnvironment) がない");
                var construct = type.GetMethods(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(method => method.Name == "__as3_construct_" + name && (method.IsFamily || method.IsPublic)).ToArray();
                foreach (var count in entry.Value.GetProperty("superArgCounts").EnumerateObject())
                    if (!construct.Any(method => Accepts(method, int.Parse(count.Name))))
                        missing.Add($"{name}: 引数 {count.Name} 個の __as3_construct_{name} がない");
                if (type.IsSealed) missing.Add($"{name}: sealed で継承できない");
            }
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void 集計にある最上位の関数と定数はAsGlobalにある()
    {
        var missing = new List<string>();
        foreach (var entry in Survey.Value.GetProperty("globals").EnumerateObject())
            missing.AddRange(Missing(typeof(AsGlobal), entry.Name, entry.Value, isStatic: true, entry.Name));
        Assert.Empty(missing);
    }

    // ---- 動的な受け手の名前のうち、入力のどのクラスにも宣言のない 137 種（集計 §7.2）の振り分け
    // Flash・組込みの API に当たる名前と、その名前を宣言している Runtime の型。`constructor` は型のメンバーではなく、AsOps.Get が返す。
    private static readonly Dictionary<string, Type[]> ApiNames = new()
    {
        ["addChild"] = [typeof(DisplayObjectContainer)], ["removeChild"] = [typeof(DisplayObjectContainer)],
        ["addEventListener"] = [typeof(EventDispatcher)],
        ["child"] = [typeof(XML), typeof(XMLList)],
        ["concat"] = [typeof(AsArray), typeof(AsVector<>)], ["join"] = [typeof(AsArray), typeof(AsVector<>)], ["push"] = [typeof(AsArray), typeof(AsVector<>)],
        ["reverse"] = [typeof(AsArray), typeof(AsVector<>)], ["shift"] = [typeof(AsArray), typeof(AsVector<>)], ["unshift"] = [typeof(AsArray), typeof(AsVector<>)],
        ["insertAt"] = [typeof(AsArray)], ["removeAt"] = [typeof(AsArray)],
        ["indexOf"] = [typeof(AsArray), typeof(AsString)], ["split"] = [typeof(AsString)], ["substr"] = [typeof(AsString)],
        ["length"] = [typeof(AsArray), typeof(AsVector<>), typeof(AsString), typeof(XMLList)],
        ["toString"] = [typeof(AsArray), typeof(AsString), typeof(AsNumber), typeof(XML), typeof(XMLList), typeof(ByteArray), typeof(Base64Encoder)],
        ["copyPixels"] = [typeof(BitmapData)], ["draw"] = [typeof(BitmapData)], ["fillRect"] = [typeof(BitmapData)], ["floodFill"] = [typeof(BitmapData)],
        ["getPixel"] = [typeof(BitmapData)], ["setPixel"] = [typeof(BitmapData)],
        ["width"] = [typeof(BitmapData), typeof(Rectangle), typeof(DisplayObject)], ["height"] = [typeof(BitmapData), typeof(Rectangle), typeof(DisplayObject)],
        ["x"] = [typeof(DisplayObject), typeof(Point), typeof(Rectangle)], ["y"] = [typeof(DisplayObject), typeof(Point), typeof(Rectangle)],
        ["z"] = [typeof(DisplayObject)], ["scaleX"] = [typeof(DisplayObject)], ["mouseX"] = [typeof(DisplayObject)], ["mouseY"] = [typeof(DisplayObject)],
        ["stage"] = [typeof(DisplayObject)], ["focus"] = [typeof(Stage)], ["gotoAndStop"] = [typeof(MovieClip)],
        ["displayAsPassword"] = [typeof(TextField)], ["textColor"] = [typeof(TextField)],
        ["data"] = [typeof(URLLoader), typeof(SharedObject)], ["flush"] = [typeof(SharedObject)], ["load"] = [typeof(URLLoader), typeof(Loader)],
        ["play"] = [typeof(Sound)],
        ["constructor"] = [],
    };

    // Flash の API に当たらない名前（Runtime に宣言しない）。理由ごとの組。受け手は原作の該当の式から調べた（plan の記録の節）。
    private static readonly Dictionary<string, string> NotApiNames = new[]
    {
        // サーバーの応答・要求の項目: URLLoader.data（`loader.data.名前`）・URLVariables（AccessClass の `_loc3_.名前`）と、
        // それを Main へ渡した Object（Main.as の `param2.名前`）。dynamic な実体の追加の名前。
        ("サーバーの応答・要求の項目", "accesskey ano chalist challengedata charaData charadata counttime delitem delmap diarylink dieid droplist encount enelist "
            + "eventtype floorname gameover giftcount id infodata ip itemData itemdata itemlist job killdata logid loginkey loginlog logver mainchara mapname mode "
            + "multiflag mycode mydata name newchara partyData partydata pass pickupdata playcount playframe playkey practice questData questdata registflag "
            + "regularflag rescue rescue0 rescuepq25 skilldata slot soul talkdata time upresettime warehouse zcnt zindex zitem zombieid"),
        // 保存の中身: SharedObject.data（`mso.data.名前`）と PlayData.save_data（Object）の項目。
        ("保存の中身の項目", "dropRandIndex ezukan gift item izukan mon_num party passCode"),
        // E4X の要素の名前: AccessClass の `xml.名前`（XML の子の要素）。
        ("XML の要素の名前", "emergeX emerge_Glutton emerge_rareEnemy emergesA emergesB emerges_yaneura mapdata mapdata1 mapdata2 mapdata3 no_variation soukomap"),
        // 言語の文面の Object: Language.as の `this.text.名前`・`myLanguage.text.名前`。
        ("文面の Object の項目", "armor attack cancel preparation save"),
        // 並べ替えの鍵: Array の要素（`mems[i] = []`・`_loc1_[i] = []` で作った Array）へ足す名前。受け手が Array（dynamic）なので、
        // 実体の追加の名前（ActionPut.as:54 `this.mems[i].score = …` → :57 sortOn("score")、HireWindow.as:713 `_loc1_[i].dm = …` → :716）。
        ("Array の要素へ足す並べ替えの鍵", "dm score"),
        // 入力のどのクラスにも宣言のない名前を、動的な受け手（`*` 型の myparent・param1）から読む・呼ぶ式。原作のソースの中に、その式へ
        // 届く経路がない: DebugQuestDialog（textClear :70-75）と TitlePiece（コンストラクター :24）は `new` がどこにもなく、
        // TitleOut.as:47（enterFrameFnc）はリスナーを足す outStart（:33）の呼出しがどこにもない。届けば ReferenceError #1069 になる形
        // （TitleOut の myparent は Main で、Main に removeTitleOut はない）。
        ("届く経路のない式の、宣言のない名前", "debugQlText debugQpText debugText removeTitleOut ss_img"),
    }.SelectMany(group => group.Item2.Split(' ').Select(name => (name, group.Item1))).ToDictionary(pair => pair.name, pair => pair.Item2);

    [Fact]
    public void 宣言のない動的な名前はFlashのAPIかそうでないかに漏れなく分かれAPIの名前はRuntimeにある()
    {
        var names = Survey.Value.GetProperty("dynamicNamesNotDeclaredInInput").EnumerateObject().Select(entry => entry.Name).ToArray();
        Assert.Equal(137, names.Length);
        Assert.Empty(ApiNames.Keys.Intersect(NotApiNames.Keys));
        Assert.Equal(names.Order(StringComparer.Ordinal), ApiNames.Keys.Concat(NotApiNames.Keys).Order(StringComparer.Ordinal));
        Assert.Equal((41, 96), (ApiNames.Count, NotApiNames.Count));
        foreach (var (name, types) in ApiNames)
            foreach (var type in types)
                Assert.True(type.GetMember(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static).Length > 0, $"{type.Name}.{name}");
        // `constructor` は実行時の型のクラスの値（設計 §4.4）。
        Assert.Same(AsClass.Of<AsObject>(), AsOps.Get(new AsObject(), "constructor"));
    }

    // ---- 契約 1・8
    [Fact]
    public void AS3の型の印はパッケージと名前の組で重ならない()
    {
        var marked = Runtime.GetExportedTypes().Select(type => (Type: type, Mark: type.GetCustomAttribute<As3PackageAttribute>(false))).Where(pair => pair.Mark is not null);
        var duplicated = marked.GroupBy(pair => pair.Mark!.Package + "." + (pair.Mark.Name ?? pair.Type.Name)).Where(group => group.Count() > 1).Select(group => group.Key);
        Assert.Empty(duplicated);
        Assert.Same(typeof(Sprite), Resolve("Sprite", "flash.display"));
        Assert.Same(typeof(AsMath), Resolve("Math", ""));
    }

    // 契約 8: [As3Stub] のメンバーは、呼ぶと AsNotImplementedException。Runtime の全部の印を反射で呼んで確かめる。
    // プロパティに付いた印は読み書きの両方、アクセサーに付いた印はその側だけ。
    [Fact]
    public void 未実装の印のメンバーはすべて呼ぶとAsNotImplementedExceptionになる()
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var environment = new FlashEnvironment();
        var called = new List<string>();
        var wrong = new List<string>();

        void Call(MethodBase method, string label)
        {
            var arguments = method.GetParameters().Select(p => p.ParameterType == typeof(FlashEnvironment) ? environment
                : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType)
                : p.IsDefined(typeof(ParamArrayAttribute), false) ? Array.CreateInstance(p.ParameterType.GetElementType()!, 0) : null).ToArray();
            // 受け手は、構築を通さない空の実体（抽象の型は、Runtime の中の具体の派生）。印のメンバーは実体の状態を読まずに例外にする。
            object? target = null;
            if (!method.IsStatic && method is not ConstructorInfo)
                target = RuntimeHelpers.GetUninitializedObject(method.DeclaringType!.IsAbstract
                    ? Runtime.GetExportedTypes().First(type => !type.IsAbstract && type.IsSubclassOf(method.DeclaringType))
                    : method.DeclaringType);
            called.Add(label);
            try
            {
                if (method is ConstructorInfo constructor) constructor.Invoke(BindingFlags.DoNotWrapExceptions, null, arguments, null);
                else method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, arguments, null);
                wrong.Add($"{label}: 例外にならない");
            }
            catch (AsNotImplementedException) { }
            catch (Exception other) { wrong.Add($"{label}: {other.GetType().Name}"); }
        }

        foreach (var type in Runtime.GetTypes().Where(type => !type.IsGenericTypeDefinition))
            foreach (var member in type.GetMembers(All))
            {
                string label = $"{type.Name}.{member.Name}";
                bool marked = member.IsDefined(typeof(As3StubAttribute), false);
                switch (member)
                {
                    case PropertyInfo property when marked:
                        if (property.GetMethod is { } getter) Call(getter, label + " の読取り");
                        if (property.SetMethod is { } setter) Call(setter, label + " の書込み");
                        break;
                    case MethodBase method when marked:
                        Call(method, label);
                        break;
                }
            }
        Assert.Empty(wrong);
        // 型ごとに1つ以上（集計にある、ホストか未確定の規則が要る型）。
        foreach (string expected in new[]
        {
            "DisplayObject.width", "Stage.get_quality", "Loader.load", "BitmapData.merge",
            "TextField.get_defaultTextFormat", "SoundTransform.get_pan", "URLLoader.close",
            "Date..ctor", "XML.GetIndex", "XMLList.SetNamed", "AsGlobal.navigateToURL",
        })
            Assert.Contains(called, label => label.StartsWith(expected, StringComparison.Ordinal));
    }
}
