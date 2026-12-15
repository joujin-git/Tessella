// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Tessella.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Core.Tray;

/// <summary>
/// 트레이 아이콘(Shell_NotifyIcon, NOTIFYICON_VERSION_4). 풍선 알림은 쓰지 않는다(CLAUDE.md 구현 원칙 — 알림 설정 레지스트리 키가 생긴다).
/// KoEnVue NotifyIconManager 교훈: NIM_ADD 가 실패로 보고해도 실제로는 등록됐을 수 있다 — NIM_MODIFY 로 확인한다.
/// HICON 은 호출자 것이다(여기서 해제하지 않는다).
/// </summary>
internal sealed unsafe class NotifyIcon
{
    private const int TooltipMax = 127;

    private readonly HWND _owner;
    private readonly uint _callbackMessage;
    private readonly uint _id;
    private bool _added;

    public NotifyIcon(HWND owner, uint callbackMessage, uint id)
    {
        _owner = owner;
        _callbackMessage = callbackMessage;
        _id = id;
    }

    public bool IsAdded => _added;

    public bool Add(HICON icon, string tip)
    {
        var nid = NewData();
        nid.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP;
        nid.uCallbackMessage = _callbackMessage;
        nid.hIcon = icon;
        SetTip(ref nid, tip);
        if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, &nid))
        {
            int err = Marshal.GetLastPInvokeError();
            if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, &nid))
            {
                Log.Warn($"Shell_NotifyIcon NIM_ADD failed: {err}");
                return false;
            }
            Log.Info($"Shell_NotifyIcon NIM_ADD reported {err} but the icon exists; adopting it");
        }
        nid.Anonymous.uVersion = PInvoke.NOTIFYICON_VERSION_4;
        if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, &nid))
            Log.Warn($"Shell_NotifyIcon NIM_SETVERSION failed: {Marshal.GetLastPInvokeError()}");
        _added = true;
        return true;
    }

    public void Update(HICON icon, string tip)
    {
        if (!_added) return;
        var nid = NewData();
        nid.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP;
        nid.hIcon = icon;
        SetTip(ref nid, tip);
        if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, &nid))
            Log.Debug("Shell_NotifyIcon NIM_MODIFY skipped");
    }

    public void Remove()
    {
        var nid = NewData();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, &nid);
        _added = false;
    }

    /// <summary>탐색기가 다시 시작됐을 때(TaskbarCreated) — 등록 상태를 잊고 다시 더한다.</summary>
    public void ForgetRegistration() => _added = false;

    private NOTIFYICONDATAW NewData() => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = _owner,
        uID = _id,
    };

    private static void SetTip(ref NOTIFYICONDATAW nid, string tip)
    {
        ReadOnlySpan<char> src = tip.AsSpan();
        int len = Math.Min(src.Length, TooltipMax);
        Span<char> dst = nid.szTip.AsSpan();
        src[..len].CopyTo(dst);
        dst[len] = '\0';
    }
}
