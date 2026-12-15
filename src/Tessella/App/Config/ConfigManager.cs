// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App.Localization;
using Tessella.Core.Files;
using Tessella.Core.Logging;

namespace Tessella.App.Config;

/// <summary>
/// 설정 파일 읽기·감시·기본값 복원(CFG-05 「설정 파일」 — KoEnVue 와 같은 규칙).
/// <list type="bullet">
/// <item>읽지 못하는 파일(문법 오류·잘못된 값)은 덮어쓰지 않는다. 직전 설정(처음이면 기본값)으로 계속하고 알린다.</item>
/// <item>Tessella 가 파일을 쓰는 것은 처음 실행 때 기본 파일 만들기와 기본값 복원(먼저 .bak 으로 보관) 두 경우뿐이다.</item>
/// <item>파일이 바뀌면(1초마다 확인) 다시 읽는다. 끄는 중에는 끌기가 끝난 뒤 반영한다(호출자가 <see cref="Poll"/> 을 미룬다).</item>
/// </list>
/// </summary>
internal sealed class ConfigManager
{
    private readonly AppFiles _files;
    private DateTime _lastWrite;
    private long _lastLength = -1;
    private DateTime _pendingSince;
    private bool _pending;

    public ConfigManager(AppFiles files)
    {
        _files = files;
        Current = Settings.Defaults;
    }

    public Settings Current { get; private set; }

    /// <summary>마지막으로 읽을 때 오류가 있었는가(트레이 툴팁에 알린다).</summary>
    public bool HasError { get; private set; }

    /// <summary>설정이 바뀌었을 때(즉시 반영).</summary>
    public event Action<Settings>? Changed;

    /// <summary>처음 읽을 때 난 오류의 메시지 상자 내용 — 그때는 아직 <see cref="Error"/> 를 받는 쪽이 없어서 본체가 시작할 때 띄운다(2026-12-15 리뷰).</summary>
    public string? InitialErrorMessage { get; private set; }

    /// <summary>설정 파일 오류를 알릴 때(메시지 상자 내용).</summary>
    public event Action<string>? Error;

    /// <summary>처음 읽기. 파일이 없으면 기본 파일을 만든다(쓸 수 있을 때만).</summary>
    public void LoadInitial()
    {
        if (!File.Exists(_files.ConfigPath))
        {
            if (_files.IsWritable)
            {
                try
                {
                    AppFiles.WriteAtomic(_files.ConfigPath, DefaultConfigText.Build(Strings.IsKorean));
                    Log.Info("created default settings file");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Warn($"could not create settings file: {ex.Message}");
                }
            }
            Current = Settings.Defaults;
            Remember();
            return;
        }
        ReadAndApply(initial: true);
        Remember();
    }

    /// <summary>파일이 바뀌었는지 본다. 바뀌었으면 잠깐(편집기가 다 쓸 때까지) 기다렸다가 다시 읽는다.</summary>
    public void Poll()
    {
        (DateTime write, long length) = Stamp();
        if (write != _lastWrite || length != _lastLength)
        {
            if (!_pending)
            {
                _pending = true;
                _pendingSince = DateTime.UtcNow;
                return;
            }
            if (DateTime.UtcNow - _pendingSince < TimeSpan.FromMilliseconds(300)) return;
            _pending = false;
            Remember();
            if (length < 0)
            {
                // 지워졌다 — 직전 설정으로 계속한다(다시 만들지 않는다: Tessella 가 쓰는 경우는 두 가지뿐).
                Log.Info("settings file removed; keeping current settings");
                return;
            }
            ReadAndApply(initial: false);
        }
        else
        {
            _pending = false;
        }
    }

    /// <summary>기본값 복원 — 지금 파일을 <c>Tessella_config.bak.json</c> 으로 보관하고 기본 파일을 쓴다.</summary>
    public string? ResetToDefaults()
    {
        if (!_files.IsWritable) return "read-only folder";
        try
        {
            if (File.Exists(_files.ConfigPath)) File.Copy(_files.ConfigPath, _files.ConfigBackupPath, overwrite: true);
            AppFiles.WriteAtomic(_files.ConfigPath, DefaultConfigText.Build(Strings.IsKorean));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }
        Log.Info("settings reset to defaults (backup: Tessella_config.bak.json)");
        Remember();
        HasError = false;
        Current = Settings.Defaults;
        Changed?.Invoke(Current);
        return null;
    }

    private void ReadAndApply(bool initial)
    {
        string text;
        try
        {
            text = ReadShared(_files.ConfigPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"settings file unreadable: {ex.Message}");
            return; // 다른 프로그램이 잠깐 잡고 있다 — 다음 확인에서 다시 읽는다.
        }

        Settings? parsed = SettingsCompiler.Parse(text, out List<string> errors);
        if (parsed is null)
        {
            HasError = true;
            string details = string.Join("\n", errors);
            // 로그는 영어로 남긴다(화면 문구만 한국어 — CLAUDE.md 기술 스택).
            List<string> english = Strings.InEnglish(() => { SettingsCompiler.Parse(text, out List<string> e); return e; });
            Log.Warn($"settings file has errors; keeping {(initial ? "defaults" : "previous settings")}: {string.Join(" | ", english)}");
            string message = initial
                ? Strings.ConfigErrorUseDefaults(details, _files.ConfigPath)
                : Strings.ConfigErrorKeepPrevious(details, _files.ConfigPath);
            if (initial) InitialErrorMessage = message;
            Error?.Invoke(message);
            return;
        }
        HasError = false;
        Current = parsed;
        Log.Info(initial ? "settings loaded" : "settings reloaded");
        Changed?.Invoke(parsed);
    }

    private static string ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private void Remember() => (_lastWrite, _lastLength) = Stamp();

    private (DateTime, long) Stamp()
    {
        try
        {
            var fi = new FileInfo(_files.ConfigPath);
            return fi.Exists ? (fi.LastWriteTimeUtc, fi.Length) : (default, -1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (_lastWrite, _lastLength);
        }
    }
}
