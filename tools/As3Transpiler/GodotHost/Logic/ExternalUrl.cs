namespace As3Transpiler.GodotHost;

// navigateToURL の口（FlashEnvironment.NavigateToUrl）へ渡された URL を、OS のブラウザで開いてよいか（plan「原作のリプレイ」§1.3。Godot に依らない）。
// 開くのは http・https の絶対 URL だけ（原作の URL: TwitterButton.as:123・Main.as:27）。ほかは HostMain が開かずにログへ書く（Ruffle f442d833 の
// desktop も javascript: は開かない: frontend-utils/src/backends/navigator.rs:178-183）。
public static class ExternalUrl
{
    public static bool CanOpen(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
}
