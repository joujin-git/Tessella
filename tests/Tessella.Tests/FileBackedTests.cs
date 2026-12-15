// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App.Config;
using Tessella.Core.Files;
using Tessella.Core.Logging;

namespace Tessella.Tests;

/// <summary>로그(정적 상태)를 쓰는 테스트는 한 묶음으로 차례대로 돈다.</summary>
[CollectionDefinition("Log", DisableParallelization = true)]
public class LogCollection;

/// <summary>로그 회전(docs/portable-design.md 10절), 설정 파일 처리(CFG-05).</summary>
[Collection("Log")]
public sealed class FileBackedTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "TessellaTests_" + Guid.NewGuid().ToString("N"));

    public FileBackedTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        Log.Close();
        Log.RotateBytes = 1024 * 1024;
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Log_rotates_and_keeps_at_most_two_files()
    {
        var files = new AppFiles(_dir);
        Log.RotateBytes = 2000;
        Log.MinLevel = LogLevel.Debug;
        Assert.True(Log.Open(files.LogPath, files.LogOldPath));
        for (int i = 0; i < 200; i++) Log.Info($"line {i} " + new string('x', 40));
        Log.Close();
        var names = Directory.GetFiles(_dir).Select(p => Path.GetFileName(p)!).OrderBy(n => n).ToArray();
        Assert.Equal(["Tessella_log.old.txt", "Tessella_log.txt"], names);
        Assert.True(new FileInfo(files.LogPath).Length < 4000);
        Assert.Contains("line 199", File.ReadAllText(files.LogPath));
    }

    [Fact]
    public void Log_open_fails_on_read_only_target()
    {
        var files = new AppFiles(_dir);
        File.WriteAllText(files.LogPath, "");
        File.SetAttributes(files.LogPath, FileAttributes.ReadOnly);
        try
        {
            Assert.False(Log.Open(files.LogPath, files.LogOldPath));
            Assert.False(Log.IsFileEnabled);
        }
        finally
        {
            File.SetAttributes(files.LogPath, FileAttributes.Normal);
        }
    }

    [Fact]
    public void First_run_creates_only_the_settings_file()
    {
        var files = new AppFiles(_dir);
        var cm = new ConfigManager(files);
        cm.LoadInitial();
        Assert.True(File.Exists(files.ConfigPath));
        Assert.False(cm.HasError);
        Assert.Equal(["Tessella_config.json"], Directory.GetFiles(_dir).Select(p => Path.GetFileName(p)!));
    }

    [Fact]
    public void Read_only_first_run_creates_nothing_and_uses_defaults()
    {
        var files = new AppFiles(_dir) { IsWritable = false };
        var cm = new ConfigManager(files);
        cm.LoadInitial();
        Assert.Empty(Directory.GetFiles(_dir));
        Assert.Equal(10, cm.Current.SnapDistance);
    }

    [Fact]
    public void Edited_file_is_reloaded_and_broken_file_keeps_previous()
    {
        var files = new AppFiles(_dir);
        var cm = new ConfigManager(files);
        cm.LoadInitial();
        int changed = 0, errors = 0;
        cm.Changed += _ => changed++;
        cm.Error += _ => errors++;

        Write(files, """{ "snapDistance": 25 }""");
        PollUntil(cm, () => changed == 1);
        Assert.Equal(25, cm.Current.SnapDistance);

        Write(files, """{ "snapDistance": 25, """);
        PollUntil(cm, () => errors == 1);
        Assert.Equal(25, cm.Current.SnapDistance); // 이전 설정 유지
        Assert.True(cm.HasError);
        Assert.Equal("""{ "snapDistance": 25, """, File.ReadAllText(files.ConfigPath)); // 덮어쓰지 않음
    }

    [Fact]
    public void Reset_keeps_a_backup()
    {
        var files = new AppFiles(_dir);
        Write(files, """{ "snapDistance": 42 }""");
        var cm = new ConfigManager(files);
        cm.LoadInitial();
        Assert.Equal(42, cm.Current.SnapDistance);
        Assert.Null(cm.ResetToDefaults());
        Assert.Equal(10, cm.Current.SnapDistance);
        Assert.Contains("42", File.ReadAllText(files.ConfigBackupPath));
        Assert.All(Directory.GetFiles(_dir).Select(Path.GetFileName), n => Assert.StartsWith("Tessella_", n));
    }

    private static void Write(AppFiles files, string json)
    {
        File.WriteAllText(files.ConfigPath, json);
        File.SetLastWriteTimeUtc(files.ConfigPath, DateTime.UtcNow.AddSeconds(Random.Shared.Next(1, 1000)));
    }

    private static void PollUntil(ConfigManager cm, Func<bool> done)
    {
        for (int i = 0; i < 40 && !done(); i++)
        {
            cm.Poll();
            Thread.Sleep(100);
        }
        Assert.True(done());
    }
}
