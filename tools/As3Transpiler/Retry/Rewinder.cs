using System.Text.Json;
using System.Text.Json.Nodes;

namespace As3Transpiler.Retry;

// やり直しの道具（plan 2026-12-06-retry-ticket §1.8。出力の exe は retry）。ゲームを閉じた後に、保存の場所の _InishieCloneSaveData.json（mso）を、
// 最新の死亡の階に入った時点へ戻す（§1.2 の表）。死亡は _InishieReplayLog.json の logs の項目のうち、控え deadsave（死亡の後の 4 欄）が
// 今の mso の 4 欄と全部同じ物（死亡の後に 4 欄を変える保存が入っていない: §1.3）。戻すと 4 欄が変わるので、同じ死亡に 2 回目は無い。
// ファイルは Host の FileSave の名前（パス "/" の "_" + 名前 + ".json"）と Runtime の SharedObject の形（Runtime/Save.cs の SharedObjectFormat。
// 版 1。値は {"t": 種類, "v": 値}。Object は名前と値の組の列）。終了コードは、戻した 0・戻せない（やり直せる死亡が無い・ファイルが無い・
// 形が違う）1・引数の誤り 2。
public static class Rewinder
{
    private const string SaveFile = "_InishieCloneSaveData.json";
    private const string LogFile = "_InishieReplayLog.json";
    private static readonly string[] Fields = ["chara", "party", "quest", "item"];

    // コマンド行: --save-dir <保存の場所>。
    public static int Command(string[] args, TextWriter output)
    {
        if (args is not ["--save-dir", var directory])
        {
            output.WriteLine("使い方: retry --save-dir <保存の場所>");
            return 2;
        }
        return Run(directory, output);
    }

    public static int Run(string saveDirectory, TextWriter output)
    {
        string savePath = Path.Combine(saveDirectory, SaveFile), logPath = Path.Combine(saveDirectory, LogFile);
        foreach (string path in new[] { savePath, logPath })
        {
            if (File.Exists(path)) continue;
            output.WriteLine($"ファイルがありません: {path}");
            return 1;
        }
        try
        {
            JsonNode save = JsonNode.Parse(File.ReadAllText(savePath))!;
            JsonNode data = Data(save);
            string[] now = Fields.Select(field => Text(data, field)).ToArray();
            // 合う項目は高々 1 つ（控えの chara では、死んだキャラの欄 11 がその項目の番号）。
            JsonNode? death = Member(Data(JsonNode.Parse(File.ReadAllText(logPath))!), "logs") is { } logs
                ? Pairs(logs).FirstOrDefault(log => Member(log![1]!, "deadsave") is { } dead && Fields.Select(field => Text(dead, field)).SequenceEqual(now))
                : null;
            if (death is null)
            {
                output.WriteLine("やり直せる死亡がありません（死亡の後に保存が入ったか、もう戻した）。何も書いていません。");
                return 1;
            }

            JsonNode floor = Member(death[1]!, "floor") ?? throw new FormatException("floor がありません");
            string party = Text(floor, "party");
            string[] place = party.Split("<>")[0].Split(',');
            // 写しの item は倉庫の品（欄 4 が "2"）を含まない（§1.2）ので、今の倉庫の品を元の順で後ろに足す。
            string warehouse = string.Join("/", now[3].Split('/').Where(item => item.Split(',') is { Length: > 4 } columns && columns[4] == "2"));
            Set(data, "chara", StringValue(Text(floor, "chara")));
            Set(data, "party", StringValue(party));
            Set(data, "quest", StringValue(Text(floor, "quest")));
            Set(data, "item", StringValue(string.Join("/", new[] { Text(floor, "item"), warehouse }.Where(part => part != ""))));
            Set(data, "dropRandIndex", new JsonObject { ["t"] = "n", ["v"] = "0" });
            string temporary = savePath + ".tmp";
            File.WriteAllText(temporary, save.ToJsonString());
            File.Move(temporary, savePath, overwrite: true);
            output.WriteLine($"ログ {(string?)death[0]} の階に入った時点へ戻しました（場所 {place[0]},{place[1]}）。");
            return 0;
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException)
        {
            output.WriteLine($"保存の形が違います: {error.Message} 何も書いていません。");
            return 1;
        }
    }

    // ファイルの中身（{"version":1,"data":値}）の data。
    private static JsonNode Data(JsonNode root) =>
        (int?)root["version"] == 1 && root["data"] is { } data ? data : throw new FormatException("SharedObject の版 1 の形でありません。");

    // Object の値の、名前と値の組の列。
    private static JsonArray Pairs(JsonNode bag) =>
        (string?)bag["t"] == "o" ? bag["v"]!.AsArray() : throw new FormatException("Object の値でありません。");

    // Object の値の名前の値（無ければ null）。
    private static JsonNode? Member(JsonNode bag, string name) => Pairs(bag).FirstOrDefault(pair => (string?)pair![0] == name)?[1];

    // Object の値の名前の文字列。無いか文字列でなければ形の誤り。
    private static string Text(JsonNode bag, string name) =>
        Member(bag, name) is { } value && (string?)value["t"] == "s" && (string?)value["v"] is { } text
            ? text : throw new FormatException($"{name} が文字列でありません。");

    private static JsonObject StringValue(string text) => new() { ["t"] = "s", ["v"] = text };

    // Object の値の名前の値を置き換える（無ければ後ろに足す）。
    private static void Set(JsonNode bag, string name, JsonNode value)
    {
        var pairs = Pairs(bag);
        if (pairs.FirstOrDefault(pair => (string?)pair![0] == name) is { } pair) pair[1] = value;
        else pairs.Add(new JsonArray(name, value));
    }
}
