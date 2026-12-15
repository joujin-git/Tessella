// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

namespace Tessella.Core.Files;

/// <summary>
/// exe 옆 <c>Tessella_*.*</c> 파일 경로(포터블 규칙 2). 하위 폴더를 만들지 않고, %APPDATA% 등으로 대체하지 않는다(규칙 3).
/// </summary>
internal sealed class AppFiles
{
    public AppFiles(string directory)
    {
        Directory = Path.GetFullPath(directory);
        ConfigPath = Path.Combine(Directory, "Tessella_config.json");
        ConfigBackupPath = Path.Combine(Directory, "Tessella_config.bak.json");
        StatePath = Path.Combine(Directory, "Tessella_state.json");
        LogPath = Path.Combine(Directory, "Tessella_log.txt");
        LogOldPath = Path.Combine(Directory, "Tessella_log.old.txt");
    }

    /// <summary>exe 가 있는 폴더.</summary>
    public string Directory { get; }

    public string ConfigPath { get; }
    public string ConfigBackupPath { get; }
    public string StatePath { get; }
    public string LogPath { get; }
    public string LogOldPath { get; }

    /// <summary>exe 폴더에 쓸 수 있는가. 시작할 때 로그 파일을 열어 보고 정한다(Program).</summary>
    public bool IsWritable { get; set; } = true;

    public static AppFiles ForExecutable()
    {
        string? exe = Environment.ProcessPath;
        string dir = exe is not null ? Path.GetDirectoryName(exe)! : AppContext.BaseDirectory;
        return new AppFiles(dir);
    }

    /// <summary>
    /// 파일을 안전하게 쓴다 — 같은 폴더의 <c>이름.tmp</c> 에 먼저 쓰고 바꿔 넣는다(중간에 꺼져도 원래 파일이 깨지지 않게).
    /// 임시 파일 이름도 <c>Tessella_*.*</c> 규칙을 따른다(docs/portable-design.md 1절).
    /// </summary>
    public static void WriteAtomic(string path, string content)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tmp, path, overwrite: true);
    }
}
