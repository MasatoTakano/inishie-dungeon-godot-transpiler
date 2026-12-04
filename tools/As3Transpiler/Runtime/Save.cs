using System.Globalization;
using System.Text;
using System.Text.Json;

namespace As3Transpiler.Runtime;

// flash.net の保存（SharedObject）。Godot での起動の設計 §4.2。中身は保存の口（FlashEnvironment.Save）へ、Runtime の形（下の JSON）で
// 名前とパスごとに読み書きする。Flash Player の AMF3 の形ではない（ホストの外へ出ない。原作は読み書きの両方が Runtime）。

// flash.net.SharedObject。AS3 から構築できない（getLocal が返す）。
// 規則は Ruffle f442d833 core/src/avm2/globals/flash/net/shared_object.rs:38-175 get_local（同じ名前とパスは同じ物を返す・保存から読む・
// 無ければ新しい Object）と :203-223 flush_impl（空の data は書かずに "flushed"）。原作の形（英数字の名前・パス "/"・secure なし）の
// ほかは部分の印。
[As3Package("flash.net")]
public class SharedObject : EventDispatcher
{
    private readonly FlashEnvironment _environment;
    private readonly string _name;
    private readonly string _localPath;

    private SharedObject(FlashEnvironment environment, string name, string localPath, AsObject data)
    {
        _environment = environment;
        _name = name;
        _localPath = localPath;
        this.data = data;
    }

    // localPath の null（省略）は、Ruffle では SWF のパス（"/" と別の保存。shared_object.rs:91-130）で、Host は SWF のパスを持たないので印。
    [As3PartialStub("英数字と _ のほかの文字を含む名前・null の名前")]
    [As3PartialStub("\"/\" のほかの localPath（null を含む）")]
    [As3PartialStub("secure が true")]
    [As3PartialStub("保存の口（FlashEnvironment.Save）が未設定のとき")]
    public static SharedObject getLocal(FlashEnvironment environment, string name, string? localPath = null, bool secure = false)
    {
        if (name is null || name.Length == 0 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            throw new AsNotImplementedException($"SharedObject.getLocal の名前の形: {name}");
        if (localPath != "/") throw new AsNotImplementedException($"SharedObject.getLocal の localPath: {localPath ?? "null"}");
        if (secure) throw new AsNotImplementedException("SharedObject.getLocal の secure");
        string key = localPath + "\n" + name;
        if (environment.SharedObjects.TryGetValue(key, out var existing)) return existing;
        var save = environment.Save ?? throw new AsNotImplementedException("保存の口（FlashEnvironment.Save）が未設定");
        string? stored = save.Read(name, localPath);
        var created = new SharedObject(environment, name, localPath, stored is null ? new AsObject() : SharedObjectFormat.Read(stored));
        environment.SharedObjects[key] = created;
        return created;
    }

    // 保存の中身（AS3 の Object）。
    public object data { get; }

    // 直列化して保存の口へ書く。空なら書かない。戻りは "flushed"（SharedObjectFlushStatus.FLUSHED）。
    [As3PartialStub("直列化の規則を置いていない値（String・Number・Boolean・null・undefined・Array・Object のほか、穴か名前の付いたプロパティを持つ Array、循環）")]
    [As3PartialStub("対にならないサロゲートを含む文字列（値・名前）")]
    public string flush(int minDiskSpace = 0)
    {
        var root = (AsObject)data;
        if (AsMembers.Bag(root).Count != 0) _environment.Save!.Write(_name, _localPath, SharedObjectFormat.Write(root));
        return "flushed";
    }
}

// SharedObject の中身の形（Runtime の形。JSON）。値は {"t": 種類, "v": 値} で、種類は s（String）・n（Number。double の往復の文字列 "R"）・
// b（Boolean）・null・u（undefined）・a（Array。要素の列）・o（Object。名前と値の組の列。足した順）。
internal static class SharedObjectFormat
{
    private const int Version = 1;

    public static string Write(AsObject root)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", Version);
            writer.WritePropertyName("data");
            WriteValue(writer, root, new HashSet<object>(ReferenceEqualityComparer.Instance));
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static AsObject Read(string contents)
    {
        using var document = JsonDocument.Parse(contents);
        var root = document.RootElement;
        if (root.GetProperty("version").GetInt32() != Version) throw new FormatException("SharedObject の中身の版が違います。");
        return ReadValue(root.GetProperty("data")) as AsObject ?? throw new FormatException("SharedObject の data が Object でありません。");
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value, HashSet<object> open)
    {
        writer.WriteStartObject();
        switch (AsOps.Normalize(value))
        {
            case null:
                writer.WriteString("t", "null");
                break;
            case AsUndefined:
                writer.WriteString("t", "u");
                break;
            case string text:
                writer.WriteString("t", "s");
                writer.WriteString("v", CheckSurrogates(text));
                break;
            case double number:
                writer.WriteString("t", "n");
                writer.WriteString("v", number.ToString("R", CultureInfo.InvariantCulture));
                break;
            case bool flag:
                writer.WriteString("t", "b");
                writer.WriteBoolean("v", flag);
                break;
            case AsArray array:
                if (!open.Add(array)) throw new AsNotImplementedException("SharedObject の data の循環");
                if (array.HasHoles || AsMembers.Bag(array).Count != 0)
                    throw new AsNotImplementedException("SharedObject の data の、穴か名前の付いたプロパティを持つ Array");
                writer.WriteString("t", "a");
                writer.WriteStartArray("v");
                foreach (object? element in array.Elements()) WriteValue(writer, element, open);
                writer.WriteEndArray();
                open.Remove(array);
                break;
            case AsObject bag:
                if (!open.Add(bag)) throw new AsNotImplementedException("SharedObject の data の循環");
                writer.WriteString("t", "o");
                writer.WriteStartArray("v");
                foreach (var (name, element) in AsMembers.Bag(bag))
                {
                    writer.WriteStartArray();
                    writer.WriteStringValue(CheckSurrogates(name));
                    WriteValue(writer, element, open);
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();
                open.Remove(bag);
                break;
            case var other:
                throw new AsNotImplementedException($"SharedObject の data の値の型: {AsMembers.TypeName(other.GetType())}");
        }
        writer.WriteEndObject();
    }

    // Utf8JsonWriter は対にならないサロゲートを黙って U+FFFD に置き換える（.NET 8 と 10）ので、書く前に止める。Flash Player の AMF3 の文字列（UTF-8）が
    // どう書くかは確かめていない。原作が保存する文字列（名前の入力は画面の文字盤）に、この形は無い。
    private static string CheckSurrogates(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
            else if (char.IsSurrogate(text[i])) throw new AsNotImplementedException("SharedObject の data の、対にならないサロゲートを含む文字列");
        }
        return text;
    }

    private static object? ReadValue(JsonElement element)
    {
        string kind = element.GetProperty("t").GetString()!;
        switch (kind)
        {
            case "null": return null;
            case "u": return AsUndefined.Value;
            case "s": return element.GetProperty("v").GetString();
            case "n": return double.Parse(element.GetProperty("v").GetString()!, NumberStyles.Float, CultureInfo.InvariantCulture);
            case "b": return element.GetProperty("v").GetBoolean();
            case "a":
                var array = new AsArray();
                foreach (var item in element.GetProperty("v").EnumerateArray()) array.push(ReadValue(item));
                return array;
            case "o":
                var bag = new AsObject();
                foreach (var pair in element.GetProperty("v").EnumerateArray()) bag[pair[0].GetString()!] = ReadValue(pair[1]);
                return bag;
            default:
                throw new FormatException($"SharedObject の中身の値の種類が違います: {kind}");
        }
    }
}
