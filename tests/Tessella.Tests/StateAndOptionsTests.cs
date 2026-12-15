// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App;
using Tessella.App.State;
using Tessella.App.SystemOptions;
using Tessella.App.Update;
using Tessella.Core.Files;
using Tessella.Core.Tray;

namespace Tessella.Tests;

/// <summary>상태 파일(PC·사용자별 기록, MEM-01), 자동 실행 작업 XML(CFG-08), 업데이트 확인(CFG-09), 명령줄, 아이콘 변환.</summary>
public sealed class StateAndOptionsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "TessellaTests_" + Guid.NewGuid().ToString("N"));

    public StateAndOptionsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Machine_records_are_kept_apart()
    {
        var files = new AppFiles(_dir);
        var pcA = new StateStore(files, "aaaa");
        pcA.ThisMachine.DisableWindowSnap = true;
        pcA.ThisMachine.Autostart = true;
        Assert.True(pcA.Save());

        // 같은 폴더를 다른 PC(다른 식별자)에서 열면 거기서는 꺼진 것으로 보인다.
        var pcB = new StateStore(files, "bbbb");
        Assert.Null(pcB.FindThisMachine());
        pcB.ThisMachine.RunAsAdmin = true;
        pcB.Save();

        var again = new StateStore(files, "aaaa");
        Assert.True(again.FindThisMachine()!.DisableWindowSnap);
        Assert.False(again.FindThisMachine()!.RunAsAdmin);
        Assert.Equal(2, again.State.Machines.Count);
    }

    [Fact]
    public void Empty_machine_record_is_removed_on_save()
    {
        var files = new AppFiles(_dir);
        var s = new StateStore(files, "aaaa");
        s.ThisMachine.Autostart = true;
        s.Save();
        s.ThisMachine.Autostart = false; // 흔적 제거 뒤 — 이 PC 기록이 남지 않아야 한다(CFG-10)
        s.Save();
        Assert.DoesNotContain("aaaa", File.ReadAllText(files.StatePath));
    }

    [Fact]
    public void Read_only_folder_does_not_write_state()
    {
        var files = new AppFiles(_dir) { IsWritable = false };
        var s = new StateStore(files, "aaaa");
        s.State.ZoneMemory["notepad.exe"] = new ZoneMemoryEntry { Monitor = "m", Layout = "l", Zone = 1 };
        Assert.False(s.Save());
        Assert.False(File.Exists(files.StatePath));
        Assert.Single(s.State.ZoneMemory); // 실행 중에는 기억한다(MEM-01 12-15 결정)
    }

    [Fact]
    public void Corrupt_state_starts_empty()
    {
        var files = new AppFiles(_dir);
        File.WriteAllText(files.StatePath, "{ not json");
        var s = new StateStore(files, "aaaa");
        Assert.Empty(s.State.Machines);
    }

    [Fact]
    public void Zone_memory_keys_ignore_case()
    {
        var files = new AppFiles(_dir);
        var s = new StateStore(files, "aaaa");
        s.State.ZoneMemory["Notepad.exe"] = new ZoneMemoryEntry { Monitor = "m", Layout = "l", Zone = 1 };
        s.Save();
        var t = new StateStore(files, "aaaa");
        Assert.True(t.State.ZoneMemory.ContainsKey("notepad.exe"));
    }

    [Fact]
    public void Machine_id_is_a_short_hash_and_differs_per_pc_and_user()
    {
        string a = MachineIdentity.Hash("guid-1", "S-1-5-21-1");
        Assert.Equal(16, a.Length);
        Assert.Equal(a, MachineIdentity.Hash("guid-1", "S-1-5-21-1"));
        Assert.NotEqual(a, MachineIdentity.Hash("guid-2", "S-1-5-21-1"));
        Assert.NotEqual(a, MachineIdentity.Hash("guid-1", "S-1-5-21-2"));
        Assert.DoesNotContain("guid", a);
    }

    [Fact]
    public void Atomic_write_leaves_no_temp_file()
    {
        string p = Path.Combine(_dir, "Tessella_x.json");
        AppFiles.WriteAtomic(p, "1");
        AppFiles.WriteAtomic(p, "2");
        Assert.Equal("2", File.ReadAllText(p));
        Assert.Equal(["Tessella_x.json"], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }

    // --- CFG-08 ---

    [Fact]
    public void Task_xml_targets_this_user_and_quotes_path()
    {
        string xml = AutostartTask.BuildXml(@"D:\_portable\Tessella & Co\Tessella.exe", highest: false, @"PC\joe");
        Assert.Contains("<UserId>PC\\joe</UserId>", xml);
        Assert.Contains("<RunLevel>LeastPrivilege</RunLevel>", xml);
        Assert.Contains("<Command>&quot;D:\\_portable\\Tessella &amp; Co\\Tessella.exe&quot;</Command>", xml);
        Assert.Contains("<RunLevel>HighestAvailable</RunLevel>", AutostartTask.BuildXml(@"C:\T.exe", highest: true, @"PC\joe"));
    }

    [Fact]
    public void Task_query_xml_is_parsed()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>PC\joe</UserId></LogonTrigger></Triggers>
              <Principals><Principal id="Author"><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings><Enabled>false</Enabled></Settings>
              <Actions Context="Author"><Exec><Command>"D:\_portable\Tessella &amp; Co\Tessella.exe"</Command></Exec></Actions>
            </Task>
            """;
        var info = AutostartTask.Parse(xml)!;
        Assert.Equal(@"D:\_portable\Tessella & Co\Tessella.exe", info.Command);
        Assert.False(info.Enabled);
        Assert.Equal("HighestAvailable", info.RunLevel);
    }

    // --- CFG-09 ---

    [Fact]
    public void Release_json_is_parsed_and_prereleases_skipped()
    {
        var r = UpdateChecker.Parse("""{ "tag_name": "v0.2.0.0", "html_url": "https://github.com/joujin-git/Tessella/releases/tag/v0.2.0.0", "prerelease": false, "draft": false }""");
        Assert.Equal("0.2.0.0", r!.Version);
        Assert.StartsWith("https://github.com/", r.Url);
        Assert.Null(UpdateChecker.Parse("""{ "tag_name": "v0.3.0.0", "prerelease": true }"""));
        Assert.Null(UpdateChecker.Parse("""{ "tag_name": "nightly" }"""));
        // 다른 사이트 주소는 받지 않는다.
        Assert.StartsWith("https://github.com/joujin-git/Tessella", UpdateChecker.Parse("""{ "tag_name": "v1.0.0.0", "html_url": "https://evil.example/x" }""")!.Url);
    }

    [Theory]
    [InlineData("0.2.0.0", "0.1.0.0", true)]
    [InlineData("0.1.0.1", "0.1.0.0", true)]
    [InlineData("0.1.0.0", "0.1.0.0", false)]
    [InlineData("0.1", "0.1.0.0", false)]
    [InlineData("0.0.9.9", "0.1.0.0", false)]
    [InlineData("bad", "0.1.0.0", false)]
    public void Version_compare(string candidate, string current, bool newer) => Assert.Equal(newer, UpdateChecker.IsNewer(candidate, current));

    // --- 명령줄 ---

    [Fact]
    public void Command_line_parsing()
    {
        var c = CommandLine.Parse(["--elevated", "--wait-pid", "1234", "--expect-user", "S-1-5-21-9", "--instance-tag", "e2e"]);
        Assert.True(c.Elevated);
        Assert.Equal(1234u, c.WaitPid);
        Assert.Equal("S-1-5-21-9", c.ExpectUserSid);
        Assert.Equal(".e2e", c.InstanceSuffix);
        Assert.Contains("--instance-tag e2e", c.PassThrough);
        Assert.Equal("", CommandLine.Parse(["--instance-tag", "../x"]).InstanceSuffix);
        Assert.Null(CommandLine.Parse(["--wait-pid", "-1"]).WaitPid);
    }

    // --- 트레이 아이콘 ---

    [Fact]
    public void Paused_icon_is_gray_and_badge_is_drawn()
    {
        var px = Enumerable.Repeat(0xFF3B82F6u, 16 * 16).ToArray();
        IconPixels.Transform(px, 16, 16, gray: true, badge: false);
        uint p = px[0];
        Assert.Equal((p >> 16) & 0xFF, (p >> 8) & 0xFF);
        Assert.Equal((p >> 8) & 0xFF, p & 0xFF);
        Assert.True((p >> 24) < 0xFF);

        var q = new uint[16 * 16];
        IconPixels.Transform(q, 16, 16, gray: false, badge: true);
        Assert.Equal(0u, q[0]);                  // 왼쪽 위는 그대로
        Assert.NotEqual(0u, q[13 * 16 + 13]);    // 오른쪽 아래 점
    }

    [Fact]
    public void App_version_has_four_parts() => Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", AppVersion.Current);
}

/// <summary>상태 파일 — 같은 폴더를 두 사용자가 동시에 써도 서로의 PC 기록을 지우지 않는다(2026-12-15 리뷰).</summary>
public sealed class StateMergeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "TessellaTests_" + Guid.NewGuid().ToString("N"));

    public StateMergeTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Concurrent_users_keep_each_others_records()
    {
        var files = new Tessella.Core.Files.AppFiles(_dir);
        var userA = new Tessella.App.State.StateStore(files, "aaaa");
        var userB = new Tessella.App.State.StateStore(files, "bbbb"); // 둘 다 빈 파일에서 시작
        userA.ThisMachine.DisableWindowSnap = true;
        userA.ThisMachine.SnapChanged = true;
        userA.ThisMachine.SnapPrevious = 1;
        Assert.True(userA.Save());
        userB.ThisMachine.Autostart = true;
        Assert.True(userB.Save()); // B 는 A 의 기록을 모른 채 저장한다

        var check = new Tessella.App.State.StateStore(files, "cccc");
        Assert.Contains(check.State.Machines, m => m.Id == "aaaa" && m.SnapPrevious == 1);
        Assert.Contains(check.State.Machines, m => m.Id == "bbbb" && m.Autostart);
    }
}
