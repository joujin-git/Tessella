// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App.Localization;
using Tessella.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.App.Tray;

/// <summary>
/// 메시지 상자. 풍선 알림 대신 쓴다(CLAUDE.md 구현 원칙). 알리기만 하는 상자는 따로 스레드에서 띄워 메인 메시지 루프(끌기 처리)를 막지 않는다.
/// </summary>
internal static class MessageBoxes
{
    internal enum Kind
    {
        Info,
        Warning,
        Error,
    }

    /// <summary>테스트·자동 실행용 — true 면 상자를 띄우지 않고 로그만 남긴다(환경 변수 TESSELLA_NO_DIALOGS=1).</summary>
    public static bool Suppressed { get; set; } = Environment.GetEnvironmentVariable("TESSELLA_NO_DIALOGS") == "1";

    public static void ShowAsync(string text, Kind kind)
    {
        // 내용은 화면 언어라 로그에 적지 않는다(로그는 영어 — 부르는 쪽이 영어로 따로 남긴다).
        Log.Info($"message box shown ({kind})");
        if (Suppressed) return;
        var t = new Thread(() => Show(text, kind)) { IsBackground = true, Name = "Tessella.MessageBox" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public static void Show(string text, Kind kind)
    {
        if (Suppressed) return;
        PInvoke.MessageBox(HWND.Null, text, Strings.Caption, Style(kind));
    }

    /// <summary>예·아니요를 묻는다(메인 스레드에서 — 결과가 필요하다).</summary>
    public static bool Confirm(string text)
    {
        if (Suppressed) return true;
        var r = PInvoke.MessageBox(HWND.Null, text, Strings.Caption,
            MESSAGEBOX_STYLE.MB_YESNO | MESSAGEBOX_STYLE.MB_ICONQUESTION | MESSAGEBOX_STYLE.MB_DEFBUTTON2 | MESSAGEBOX_STYLE.MB_SETFOREGROUND | MESSAGEBOX_STYLE.MB_TOPMOST);
        return r == MESSAGEBOX_RESULT.IDYES;
    }

    private static MESSAGEBOX_STYLE Style(Kind kind) =>
        MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_SETFOREGROUND | MESSAGEBOX_STYLE.MB_TOPMOST | kind switch
        {
            Kind.Warning => MESSAGEBOX_STYLE.MB_ICONWARNING,
            Kind.Error => MESSAGEBOX_STYLE.MB_ICONERROR,
            _ => MESSAGEBOX_STYLE.MB_ICONINFORMATION,
        };
}
