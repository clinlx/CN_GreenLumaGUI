using CN_GreenLumaGUI.tools;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Xunit;

namespace CN_GreenLumaGUI.Tests;

public class PatchModeSwitchTests
{
    [Fact]
    public void FamilyPatchOverrideUsesNewestMainDllAndKeepsBuiltInLoader()
    {
        var root = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_PatchOverride_").FullName;
        try
        {
            var overrideDirectory = Path.Combine(root, "override");
            var steamDirectory = Path.Combine(root, "steam");
            Directory.CreateDirectory(overrideDirectory);
            Directory.CreateDirectory(steamDirectory);
            File.WriteAllBytes(Path.Combine(overrideDirectory, "InsaneFamily.dll"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(overrideDirectory, "InsaneFamilyPatch_1.2.2.dll"), new byte[] { 2 });
            File.WriteAllBytes(Path.Combine(overrideDirectory, "InsaneFamilyPatch_1.3.0.dll"), new byte[] { 3 });
            File.WriteAllBytes(Path.Combine(overrideDirectory, "InsaneFamilyInjector_9.9.9.dll"), new byte[] { 9 });
            File.WriteAllBytes(Path.Combine(overrideDirectory, "xinput1_4.dll"), new byte[] { 8 });

            Assert.Equal("InsaneFamilyPatch_1.3.0.dll", Path.GetFileName(FamilyPatchManager.FindOverrideDll(overrideDirectory)));
            var payloads = FamilyPatchManager.LoadPayloads(overrideDirectory);
            Assert.Equal(new byte[] { 3 }, payloads["InsaneFamily.dll"]);
            Assert.NotEqual(new byte[] { 8 }, payloads["xinput1_4.dll"]);

            FamilyPatchManager.ApplyToDirectory(steamDirectory, true, payloads);
            var steamExe = Path.Combine(steamDirectory, "steam.exe");
            Assert.Empty(FamilyPatchManager.FindMissingOrChangedFiles(steamExe, overrideDirectory));
            File.Delete(Path.Combine(steamDirectory, "InsaneFamily.dll"));
            Assert.Contains("InsaneFamily.dll", FamilyPatchManager.FindMissingOrChangedFiles(steamExe, overrideDirectory));
            FamilyPatchManager.ApplyToDirectory(steamDirectory, true, payloads);

            FamilyPatchManager.ApplyToDirectory(steamDirectory, false, new Dictionary<string, byte[]>());
            Assert.False(File.Exists(Path.Combine(steamDirectory, "InsaneFamily.dll")));
            Assert.True(File.Exists(Path.Combine(overrideDirectory, "InsaneFamilyPatch_1.3.0.dll")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void RealAppIdFlagOnlyAppliesWhenSpacewarIsEnabled()
    {
        Assert.Empty(new PatchLaunchOptions(false, false, true).Tokens);
        Assert.Equal(new[] { "-dlc" }, new PatchLaunchOptions(false, true, true).Tokens);
        Assert.Equal(new[] { "-onlinefix", "-realappid" }, new PatchLaunchOptions(true, false, true).Tokens);
    }

    [Fact]
    public void PatchFlagsApplyTogetherAndCleanupPreservesLaterUserOptions()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_PatchFlags_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            File.WriteAllText(path, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { \"LaunchOptions\" \"-existing\" } } } } } }");
            SpacewarLaunchOptions.ApplyToConfig(path, new Dictionary<long, PatchLaunchOptions>
            {
                [123] = new(true, true, true)
            });
            Assert.Equal("-existing -onlinefix -realappid -dlc", SteamVdfText.GetLaunchOptions(File.ReadAllText(path), 123));
            File.WriteAllText(path, File.ReadAllText(path).Replace("-realappid -dlc", "-realappid -dlc -user"));

            SpacewarLaunchOptions.ApplyToConfig(path, new Dictionary<long, PatchLaunchOptions>());
            Assert.Equal("-existing -user", SteamVdfText.GetLaunchOptions(File.ReadAllText(path), 123));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void DlcFlagWorksWithoutSpacewarAndDoesNotClaimUserFlag()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_PatchDlc_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            File.WriteAllText(path, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { \"LaunchOptions\" \"-dlc -existing\" } } } } } }");
            SpacewarLaunchOptions.ApplyToConfig(path, new Dictionary<long, PatchLaunchOptions> { [123] = new(false, true) });
            SpacewarLaunchOptions.ApplyToConfig(path, new Dictionary<long, PatchLaunchOptions>());
            Assert.Equal("-dlc -existing", SteamVdfText.GetLaunchOptions(File.ReadAllText(path), 123));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void ExistingSpacewarMarkerUpgradesWhenNewFlagsAreEnabled()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_PatchUpgrade_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            File.WriteAllText(path, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { \"LaunchOptions\" \"-existing\" } } } } } }");
            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 123 });
            var markerFile = path + ".cn-greenlumagui-spacewar.json";
            File.WriteAllText(markerFile, File.ReadAllText(markerFile).Replace("\"Version\":3", "\"Version\":2").Replace(",\"AddedTokens\":\"-onlinefix\"", ""));

            SpacewarLaunchOptions.ApplyToConfig(path, new Dictionary<long, PatchLaunchOptions> { [123] = new(true, true, true) });
            Assert.Equal("-existing -onlinefix -realappid -dlc", SteamVdfText.GetLaunchOptions(File.ReadAllText(path), 123));
            SpacewarLaunchOptions.ApplyToConfig(path, new Dictionary<long, PatchLaunchOptions>());
            Assert.Equal("-existing", SteamVdfText.GetLaunchOptions(File.ReadAllText(path), 123));
        }
        finally { Directory.Delete(directory, true); }
    }
    [Fact]
    public void IndependentVdfCheckRejectsAnUnrelatedSettingChange()
    {
        var original = "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"Other\" \"original\" \"apps\" { \"123\" { } } } } } }";
        var edited = "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"Other\" \"changed\" \"apps\" { \"123\" { \"LaunchOptions\" \"-onlinefix\" } } } } } }";
        var changes = new Dictionary<long, SteamVdfGuard.LaunchOptionChange>
        {
            [123] = new(null, "-onlinefix")
        };

        Assert.Throws<InvalidDataException>(() => SteamVdfGuard.Validate(original, edited, changes));
    }

    [Fact]
    public void InvalidLocalConfigIsNotWritten()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_InvalidVdf_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            var original = "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" {";
            File.WriteAllText(path, original);

            Assert.Throws<InvalidDataException>(() => SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 123 }));
            Assert.Equal(original, File.ReadAllText(path));
            Assert.False(File.Exists(path + ".cn-greenlumagui-spacewar.json"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void SpacewarAppliesOnlyToAutoLoggedInAccount()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_Accounts_").FullName;
        try
        {
            var loginDir = Directory.CreateDirectory(Path.Combine(directory, "config"));
            File.WriteAllText(Path.Combine(loginDir.FullName, "loginusers.vdf"),
                "\"users\" { \"76561197960265839\" { \"AutoLogin\" \"0\" \"Timestamp\" \"20\" } " +
                "\"76561197960265950\" { \"AutoLogin\" \"1\" \"Timestamp\" \"10\" } }");
            var localConfig = "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { } } } } }";
            foreach (var account in new[] { "111", "222" })
            {
                var configDir = Directory.CreateDirectory(Path.Combine(directory, "userdata", account, "config"));
                File.WriteAllText(Path.Combine(configDir.FullName, "localconfig.vdf"), localConfig);
            }

            SpacewarLaunchOptions.Apply(Path.Combine(directory, "steam.exe"), new long[] { 123 });
            Assert.Equal(localConfig, File.ReadAllText(Path.Combine(directory, "userdata", "111", "config", "localconfig.vdf")));
            Assert.Contains("-onlinefix", File.ReadAllText(Path.Combine(directory, "userdata", "222", "config", "localconfig.vdf")));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void SpacewarEditsOnlyItsLaunchOptionInComplexLocalConfig()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_Vdf_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            var unrelated = "\t\t\t\t\"OtherSetting\"\t\"a\\\\b\\\"c // literal\"\r\n";
            var original = "\"UserLocalConfigStore\"\r\n{\r\n\t\"Software\"\r\n\t{\r\n\t\t\"Valve\"\r\n\t\t{\r\n\t\t\t\"Steam\"\r\n\t\t\t{\r\n"
                + unrelated + "\t\t\t\t\"apps\"\r\n\t\t\t\t{\r\n\t\t\t\t\t\"123\"\r\n\t\t\t\t\t{\r\n"
                + "\t\t\t\t\t\t\"LaunchOptions\"\t\"-existing\"\r\n\t\t\t\t\t}\r\n\t\t\t\t}\r\n\t\t\t}\r\n\t\t}\r\n\t}\r\n}\r\n";
            File.WriteAllText(path, original, new UTF8Encoding(true));

            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 123, 456 });
            var edited = File.ReadAllText(path);
            Assert.Contains(unrelated, edited);
            Assert.Contains("\"LaunchOptions\"\t\"-existing -onlinefix\"", edited);
            Assert.Contains("\"456\"", edited);
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(path)[..3]);
            Assert.Equal(original, File.ReadAllText(path + ".cn-greenlumagui.bak"));

            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long>());
            var restored = File.ReadAllText(path);
            Assert.Contains(unrelated, restored);
            Assert.Contains("\"LaunchOptions\"\t\"-existing\"", restored);
            Assert.DoesNotContain("-onlinefix", restored);
            Assert.False(File.Exists(path + ".cn-greenlumagui-spacewar.json"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void ExistingOnlineFixIsNotRemovedBecauseItBelongsToTheUser()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_VdfOwner_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            var original = "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { \"LaunchOptions\" \"-onlinefix -user\" } } } } } }";
            File.WriteAllText(path, original);
            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 123 });
            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long>());
            Assert.Equal(original, File.ReadAllText(path));
            Assert.False(File.Exists(path + ".cn-greenlumagui-spacewar.json"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void CleanupPreservesOptionsAddedAfterSpacewarWasEnabled()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_UserOptions_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            File.WriteAllText(path, "\"UserLocalConfigStore\" { \"Note\" \"original\" \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { \"LaunchOptions\" \"-existing\" } } } } } }");
            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 123 });
            var userEdit = File.ReadAllText(path).Replace("\"Note\" \"original\"", "\"Note\" \"changed\"")
                .Replace("-existing -onlinefix", "-existing -onlinefix -custom");
            File.WriteAllText(path, userEdit);

            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long>());

            var result = File.ReadAllText(path);
            Assert.Contains("\"Note\" \"changed\"", result);
            Assert.Contains("\"LaunchOptions\" \"-existing -custom\"", result);
            Assert.False(File.Exists(path + ".cn-greenlumagui-spacewar.json"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void CleanupDoesNotClaimAnAmbiguousUserReplacement()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_UserReplacement_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            File.WriteAllText(path, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { \"LaunchOptions\" \"-existing\" } } } } } }");
            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 123 });
            var userEdit = File.ReadAllText(path).Replace("-existing -onlinefix", "-different -onlinefix");
            File.WriteAllText(path, userEdit);

            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long>());

            Assert.Equal(userEdit, File.ReadAllText(path));
            Assert.False(File.Exists(path + ".cn-greenlumagui-spacewar.json"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void CleanupPreservesAUserEditWhenOurSwitchWasAlreadyRemoved()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_UserRemovedSwitch_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            File.WriteAllText(path, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { } } } } } }");
            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 123 });
            var userEdit = File.ReadAllText(path).Replace("-onlinefix", "-user-choice");
            File.WriteAllText(path, userEdit);

            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long>());

            Assert.Equal(userEdit, File.ReadAllText(path));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void LegacyMarkerUsesBackupToIdentifyOurSwitch()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_LegacyMarker_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            File.WriteAllText(path, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { \"LaunchOptions\" \"-existing\" } } } } } }");
            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 123 });
            File.WriteAllText(path + ".cn-greenlumagui-spacewar.json", "[123]");
            File.WriteAllText(path, File.ReadAllText(path).Replace("-existing -onlinefix", "-existing -onlinefix -user"));

            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long>());

            Assert.Contains("\"LaunchOptions\" \"-existing -user\"", File.ReadAllText(path));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void CleanupDefersAnUnreadableConfigWithoutBlockingModeSwitch()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_UnreadableConfig_").FullName;
        try
        {
            var account = Directory.CreateDirectory(Path.Combine(directory, "userdata", "123", "config"));
            var path = Path.Combine(account.FullName, "localconfig.vdf");
            File.WriteAllText(path, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"456\" { } } } } } }");
            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 456 });
            const string userEdit = "\"UserLocalConfigStore\" { \"unfinished\"";
            File.WriteAllText(path, userEdit);

            SpacewarLaunchOptions.Apply(Path.Combine(directory, "steam.exe"), Array.Empty<long>());

            Assert.Equal(userEdit, File.ReadAllText(path));
            Assert.True(File.Exists(path + ".cn-greenlumagui-spacewar.json"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void CleanupKeepsUserOptionsWhenSpacewarCreatedTheEntry()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_NewEntryUserOptions_").FullName;
        try
        {
            var path = Path.Combine(directory, "localconfig.vdf");
            File.WriteAllText(path, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { } } } } } }");
            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long> { 123 });
            File.WriteAllText(path, File.ReadAllText(path).Replace("-onlinefix", "-onlinefix -user"));

            SpacewarLaunchOptions.ApplyToConfig(path, new HashSet<long>());

            Assert.Equal("-user", SteamVdfText.GetLaunchOptions(File.ReadAllText(path), 123));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void SwitchingAwayFromPatchRestoresOriginalFileAndRemovesManagedOnlineFix()
    {
        var directory = Directory.CreateTempSubdirectory("CN_GreenLumaGUI_ModeSwitch_").FullName;
        try
        {
            var original = new byte[] { 1, 2, 3 };
            var xinputPath = Path.Combine(directory, "xinput1_4.dll");
            var patchPath = Path.Combine(directory, "InsaneFamily.dll");
            File.WriteAllBytes(xinputPath, original);
            var configPath = Path.Combine(directory, "localconfig.vdf");
            File.WriteAllText(configPath, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"123\" { \"LaunchOptions\" \"-existing\" } } } } } }");

            FamilyPatchManager.ApplyToDirectory(directory, true, new Dictionary<string, byte[]>
            {
                ["InsaneFamily.dll"] = new byte[] { 4, 5, 6 },
                ["xinput1_4.dll"] = new byte[] { 7, 8, 9 },
            });
            SpacewarLaunchOptions.ApplyToConfig(configPath, new HashSet<long> { 123 });
            Assert.Contains("-onlinefix", File.ReadAllText(configPath));

            // Simulate a security product removing one app-owned patch file before mode switching.
            File.Delete(patchPath);
            FamilyPatchManager.ApplyToDirectory(directory, false, new Dictionary<string, byte[]>());
            SpacewarLaunchOptions.ApplyToConfig(configPath, new HashSet<long>());

            Assert.False(File.Exists(patchPath));
            Assert.Equal(original, File.ReadAllBytes(xinputPath));
            Assert.False(File.Exists(Path.Combine(directory, ".cn-greenlumagui-family-patch.json")));
            Assert.False(File.Exists(configPath + ".cn-greenlumagui-spacewar.json"));
            var launchOptions = File.ReadAllText(configPath);
            Assert.Contains("-existing", launchOptions);
            Assert.DoesNotContain("-onlinefix", launchOptions);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
