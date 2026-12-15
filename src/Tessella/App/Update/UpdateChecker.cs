// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Tessella.Core.Logging;
using Windows.Win32;
using Windows.Win32.Networking.WinHttp;

namespace Tessella.App.Update;

/// <summary>새 버전 정보.</summary>
internal sealed record ReleaseInfo(string Version, string Url);

/// <summary>
/// 업데이트 확인(CFG-09) — 시작할 때 GitHub 의 최신 정식 릴리즈를 한 번 조회한다(미리보기·초안 제외 — releases/latest).
/// 다시 시도하거나 주기적으로 확인하지 않는다. 인터넷 접속은 Windows WinHTTP 를 직접 부른다(.NET HttpClient 는 exe 를 키운다 — KoEnVue 기록).
/// 설정 <c>updateCheckEnabled</c> 가 false 면 부르지 않는다.
/// </summary>
internal sealed class UpdateChecker
{
    public const string RepositoryUrl = "https://github.com/joujin-git/Tessella";
    private const string ApiHost = "api.github.com";
    private const string ApiPath = "/repos/joujin-git/Tessella/releases/latest";

    private volatile ReleaseInfo? _latest;

    /// <summary>지금 버전보다 새 릴리즈가 있으면 그 정보.</summary>
    public ReleaseInfo? Latest => _latest;

    public void StartAsync(string currentVersion, Action onNewVersion)
    {
        var t = new Thread(() =>
        {
            try
            {
                string? json = Fetch();
                if (json is null) return;
                ReleaseInfo? info = Parse(json);
                if (info is null) return;
                Log.Info($"update check: latest release {info.Version}");
                if (IsNewer(info.Version, currentVersion))
                {
                    _latest = info;
                    onNewVersion();
                }
            }
            catch (Exception ex)
            {
                // 업데이트 확인 실패는 앱 동작과 무관하다 — 로그만 남기고 다음 실행까지 다시 하지 않는다(CFG-09).
                Log.Warn($"update check failed: {ex.Message}");
            }
        })
        { IsBackground = true, Name = "Tessella.UpdateCheck" };
        t.Start();
    }

    /// <summary>GitHub 응답 → 버전·페이지 주소. 정식 릴리즈만(초안·미리보기면 null). 순수 함수 — 단위 테스트 대상.</summary>
    public static ReleaseInfo? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) return null;
        if (!root.TryGetProperty("tag_name", out var tag) || tag.GetString() is not { } tagName) return null;
        string version = tagName.TrimStart('v', 'V');
        string url = root.TryGetProperty("html_url", out var h) && h.GetString() is { } u && u.StartsWith("https://github.com/", StringComparison.Ordinal)
            ? u
            : RepositoryUrl + "/releases/latest";
        return Version.TryParse(version, out _) ? new ReleaseInfo(version, url) : null;
    }

    /// <summary>네 자리 버전 비교.</summary>
    public static bool IsNewer(string candidate, string current) =>
        Version.TryParse(candidate, out var a) && Version.TryParse(current, out var b) && Normalize(a) > Normalize(b);

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    private static unsafe string? Fetch()
    {
        void* session = null, connect = null, request = null;
        try
        {
            session = PInvoke.WinHttpOpen("Tessella-UpdateCheck", WINHTTP_ACCESS_TYPE.WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, null, null, 0);
            if (session is null) return Fail("WinHttpOpen");
            PInvoke.WinHttpSetTimeouts(session, 5000, 5000, 5000, 10000);
            connect = PInvoke.WinHttpConnect(session, ApiHost, 443, 0);
            if (connect is null) return Fail("WinHttpConnect");
            request = PInvoke.WinHttpOpenRequest(connect, "GET", ApiPath, null, null, null, WINHTTP_OPEN_REQUEST_FLAGS.WINHTTP_FLAG_SECURE);
            if (request is null) return Fail("WinHttpOpenRequest");
            const string headers = "Accept: application/vnd.github+json\r\n";
            bool sent;
            fixed (char* h = headers) sent = PInvoke.WinHttpSendRequest(request, h, unchecked((uint)-1), null, 0, 0, 0);
            if (!sent) return Fail("WinHttpSendRequest");
            if (!PInvoke.WinHttpReceiveResponse(request, null)) return Fail("WinHttpReceiveResponse");

            uint status = 0, size = sizeof(uint), index = 0;
            const uint QueryStatusCode = 19, QueryFlagNumber = 0x20000000;
            if (!PInvoke.WinHttpQueryHeaders(request, QueryStatusCode | QueryFlagNumber, null, &status, &size, &index)) return Fail("WinHttpQueryHeaders");
            if (status != 200)
            {
                Log.Info($"update check: HTTP {status}");
                return null;
            }

            using var ms = new MemoryStream();
            byte[] buf = new byte[8192];
            while (true)
            {
                uint available = 0;
                if (!PInvoke.WinHttpQueryDataAvailable(request, &available)) return Fail("WinHttpQueryDataAvailable");
                if (available == 0) break;
                uint read = 0;
                fixed (byte* p = buf)
                {
                    if (!PInvoke.WinHttpReadData(request, p, (uint)Math.Min(available, (uint)buf.Length), &read)) return Fail("WinHttpReadData");
                }
                if (read == 0) break;
                ms.Write(buf, 0, (int)read);
                if (ms.Length > 1_000_000) return Fail("response too large");
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
        finally
        {
            if (request is not null) PInvoke.WinHttpCloseHandle(request);
            if (connect is not null) PInvoke.WinHttpCloseHandle(connect);
            if (session is not null) PInvoke.WinHttpCloseHandle(session);
        }
    }

    private static string? Fail(string what)
    {
        Log.Info($"update check: {what} failed ({Marshal.GetLastPInvokeError()})");
        return null;
    }
}
