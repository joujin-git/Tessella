// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text;

namespace Tessella.Core.Logging;

internal enum LogLevel
{
    Debug = 0,
    Info = 1,
    Warn = 2,
    Error = 3,
}

/// <summary>
/// exe 옆 <c>Tessella_log.txt</c> 에 쓰는 로그. 1MB 를 넘으면 <c>Tessella_log.old.txt</c> 로 바꾸고 새로 쓴다 —
/// 로그 파일은 늘 두 개 이하다(docs/portable-design.md 10절). 창 제목은 적지 않는다(개인 정보 — 1절).
/// 읽기 전용 폴더에서는 파일 없이 동작한다(포터블 규칙 3). 여러 스레드에서 불러도 된다.
/// </summary>
internal static class Log
{
    /// <summary>로그를 바꾸는 크기. 테스트에서 줄여 회전을 확인한다.</summary>
    internal static long RotateBytes { get; set; } = 1024 * 1024;

    private static readonly Lock Gate = new();
    private static string? _path;
    private static string? _oldPath;
    private static FileStream? _stream;
    private static volatile LogLevel _minLevel = LogLevel.Info;

    /// <summary>파일에 쓰고 있는가(읽기 전용 폴더면 false).</summary>
    public static bool IsFileEnabled
    {
        get { lock (Gate) return _stream is not null; }
    }

    public static LogLevel MinLevel
    {
        get => _minLevel;
        set => _minLevel = value;
    }

    /// <summary>파일을 연다. 실패하면 false — 호출자가 읽기 전용 모드로 판정한다.</summary>
    public static bool Open(string path, string oldPath)
    {
        lock (Gate)
        {
            CloseCore();
            _path = path;
            _oldPath = oldPath;
            try
            {
                _stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _stream = null;
                return false;
            }
        }
    }

    public static void Close()
    {
        lock (Gate) CloseCore();
    }

    private static void CloseCore()
    {
        try { _stream?.Dispose(); }
        catch (IOException) { }
        _stream = null;
    }

    public static bool IsEnabled(LogLevel level) => level >= _minLevel;

    public static void Debug(string message) => Write(LogLevel.Debug, message);
    public static void Info(string message) => Write(LogLevel.Info, message);
    public static void Warn(string message) => Write(LogLevel.Warn, message);
    public static void Error(string message) => Write(LogLevel.Error, message);

    public static void Write(LogLevel level, string message)
    {
        if (level < _minLevel) return;
        string tag = level switch
        {
            LogLevel.Debug => "DBG",
            LogLevel.Info => "INF",
            LogLevel.Warn => "WRN",
            _ => "ERR",
        };
        string line = string.Create(CultureInfo.InvariantCulture,
            $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{tag}] {message}\r\n");
        lock (Gate)
        {
            if (_stream is null) return;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(line);
                _stream.Write(bytes, 0, bytes.Length);
                _stream.Flush();
                if (_stream.Length >= RotateBytes) RotateCore();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 디스크가 빠졌거나(USB) 꽉 찼다 — 로그 때문에 앱이 멈추면 안 되므로 조용히 버린다. 다음 줄에서 다시 시도한다.
            }
        }
    }

    private static void RotateCore()
    {
        if (_path is null || _oldPath is null) return;
        CloseCore();
        try
        {
            File.Move(_path, _oldPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 바꾸지 못하면 같은 파일에 계속 쓴다(다음 회전에서 다시 시도).
        }
        try
        {
            _stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _stream = null;
        }
    }
}
