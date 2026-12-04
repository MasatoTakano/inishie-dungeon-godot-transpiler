using System.Runtime.InteropServices;
using System.Text;

namespace As3Transpiler.GodotHost;

// macOS の App Translocation（隔離の印が付いたまま開いた .app を、macOS が読み取り専用の別の場所 …/AppTranslocation/<UUID>/d/ へ写して動かす）
// の元の .app のパスを取る（plan「Linux・macOS 対応」§1.10）。書き出した macOS で、見かけの基準の場所に資産が無いときだけ HostMain が呼ぶ
// （Windows・Linux と tests からは届かない。Logic/ の外）。関数は Security.framework の SecTranslocateIsTranslocatedURL・
// SecTranslocateCreateOriginalPathForURL（macOS 10.12 から。公開の文書と SDK のヘッダーには無い。宣言は Apple の公開のソース apple-oss-distributions/Security の OSX/libsecurity_translocate/lib/SecTranslocate.h）。
// CFURL は CoreFoundation（CFURL.h・CFError.h）。呼び方（CFURL の作り方・PATH_MAX の buffer・CFErrorGetCode・CFRelease）は同じソースの
// SecurityTool/macOS/translocate.c（security の translocate-check・translocate-original-path）と同じ。ライブラリのパスは dotnet/runtime の
// Interop.Libraries.cs の CoreFoundation と同じ書き方。
internal static class AppTranslocation
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int PathMax = 1024;   // macOS の PATH_MAX（sys/syslimits.h）。CFURLGetFileSystemRepresentation の buffer はこれ以上

    // Boolean SecTranslocateIsTranslocatedURL(CFURLRef path, bool *isTranslocated, CFErrorRef *error): 成功で真（答えは isTranslocated）、失敗で偽と error。
    [DllImport(Security)]
    private static extern byte SecTranslocateIsTranslocatedURL(IntPtr path, out byte isTranslocated, out IntPtr error);

    // CFURLRef SecTranslocateCreateOriginalPathForURL(CFURLRef translocatedPath, CFErrorRef *error): 元のパス（写されていなければ入力の写し）。
    // 失敗で NULL と error。返った物は retained（呼び手が CFRelease）。
    [DllImport(Security)]
    private static extern IntPtr SecTranslocateCreateOriginalPathForURL(IntPtr translocatedPath, out IntPtr error);

    // CFURLRef CFURLCreateFromFileSystemRepresentation(CFAllocatorRef allocator, const UInt8 *buffer, CFIndex bufLen, Boolean isDirectory)
    [DllImport(CoreFoundation)]
    private static extern IntPtr CFURLCreateFromFileSystemRepresentation(IntPtr allocator, byte[] buffer, nint bufLen, byte isDirectory);

    // Boolean CFURLGetFileSystemRepresentation(CFURLRef url, Boolean resolveAgainstBase, UInt8 *buffer, CFIndex maxBufLen)
    [DllImport(CoreFoundation)]
    private static extern byte CFURLGetFileSystemRepresentation(IntPtr url, byte resolveAgainstBase, byte[] buffer, nint maxBufLen);

    // CFIndex CFErrorGetCode(CFErrorRef err)
    [DllImport(CoreFoundation)]
    private static extern nint CFErrorGetCode(IntPtr err);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(IntPtr cf);

    private const string Guidance = "README.txt の macOS の所（フォルダへのアクセスの許可・うまくいかないときの手順）を見てください。";

    // app（.app のパス）が写されて動いているなら元の .app のパス、写されていなければ null。関数が失敗したとき、関数かライブラリが見つからないとき
    // （公開の API でないので、将来の macOS で消え得る）は止める（起動の誤り。黙って写した先を使わない）。
    public static string? OriginalPath(string app)
    {
        try
        {
            return Lookup(app);
        }
        catch (Exception exception) when (exception is EntryPointNotFoundException or DllNotFoundException)
        {
            throw new InvalidOperationException($"macOS の SecTranslocate の関数を呼べません（{exception.GetType().Name}）: {app}。{Guidance}");
        }
    }

    private static string? Lookup(string app)
    {
        byte[] path = Encoding.UTF8.GetBytes(app);
        IntPtr url = CFURLCreateFromFileSystemRepresentation(IntPtr.Zero, path, path.Length, 1);
        if (url == IntPtr.Zero) throw new InvalidOperationException($"macOS の CFURLCreateFromFileSystemRepresentation が失敗しました: {app}");
        try
        {
            if (SecTranslocateIsTranslocatedURL(url, out byte translocated, out IntPtr error) == 0)
                throw Failure("SecTranslocateIsTranslocatedURL", app, error);
            if (translocated == 0) return null;
            IntPtr original = SecTranslocateCreateOriginalPathForURL(url, out error);
            if (original == IntPtr.Zero) throw Failure("SecTranslocateCreateOriginalPathForURL", app, error);
            try
            {
                var buffer = new byte[PathMax];
                if (CFURLGetFileSystemRepresentation(original, 1, buffer, buffer.Length) == 0)
                    throw new InvalidOperationException($"macOS の CFURLGetFileSystemRepresentation が失敗しました（{app} の元の場所）");
                return Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
            }
            finally
            {
                CFRelease(original);
            }
        }
        finally
        {
            CFRelease(url);
        }
    }

    // 関数の失敗（error は POSIX の誤りの番号を持つ CFError。呼び手が CFRelease）を、起動の誤りの案内にする。
    private static InvalidOperationException Failure(string function, string app, IntPtr error)
    {
        string code = error == IntPtr.Zero ? "番号なし" : $"誤りの番号 {CFErrorGetCode(error)}";
        if (error != IntPtr.Zero) CFRelease(error);
        return new InvalidOperationException($"macOS の {function} が失敗しました（{code}）: {app}。{Guidance}");
    }
}
