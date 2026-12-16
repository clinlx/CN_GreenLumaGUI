using CN_GreenLumaGUI.tools;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace CN_GreenLumaGUI.Tests;

public class PatchModeSwitchTests
{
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
