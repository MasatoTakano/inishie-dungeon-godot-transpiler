using System.Text.Json;
using System.Text.Json.Nodes;

namespace As3Transpiler.Retry;

// やり直しの道具（plan 2026-12-06-retry-ticket の T5・§1.2・§1.8。出力の exe は retry）。ゲームを閉じた後に、保存の場所の
// _InishieCloneSaveData.json（mso）を、最後にダンジョンの階に入った時点の保存へ戻す。その保存は _InishieReplayLog.json の entrysave（疑似サーバが
// 迷宮の階〔場所 1〜15〕の地図の要求で、その時点の mso の全部の欄を写した物: 意図差分 AccessClass.as:1440）。mso を写しの欄（元の順）にし、
// 図鑑（ezukan・izukan。増えるだけの記録）だけ今の値を後ろに置く（今に無ければ置かない）。今の mso にだけある欄は消える。写しは変えないので、
// 何度戻しても同じ保存になる。ファイルは Host の FileSave の名前（パス "/" の "_" + 名前 + ".json"）と Runtime の SharedObject の形
// （Runtime/Save.cs の SharedObjectFormat。版 1。値は {"t": 種類, "v": 値}。Object は名前と値の組の列）。終了コードは、戻した 0・戻せない
// （写しが無い・ファイルが無い・形が違う）1・引数の誤り 2。
public static class Rewinder
{
    private const string SaveFile = "_InishieCloneSaveData.json";
    private const string LogFile = "_InishieReplayLog.json";
    private static readonly string[] Zukan = ["ezukan", "izukan"];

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
            if (Member(Data(JsonNode.Parse(File.ReadAllText(logPath))!), "entrysave") is not { } entry)
            {
                output.WriteLine("戻せる階がありません（ダンジョンの階に入った写しが無い）。何も書いていません。");
                return 1;
            }

            string[] place = Text(entry, "party").Split("<>")[0].Split(',');
            var pairs = new JsonArray();
            foreach (JsonNode? pair in Pairs(entry).Where(pair => !Zukan.Contains((string?)pair![0])))
                pairs.Add(pair!.DeepClone());
            foreach (string name in Zukan)
                if (Member(data, name) is { } value) pairs.Add(new JsonArray(name, value.DeepClone()));
            save["data"] = new JsonObject { ["t"] = "o", ["v"] = pairs };
            string temporary = savePath + ".tmp";
            File.WriteAllText(temporary, save.ToJsonString());
            File.Move(temporary, savePath, overwrite: true);
            output.WriteLine($"最後に入った階（場所 {place[0]},{place[1]}）の入った時点へ戻しました。");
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
}
