using UsageCore.Config;
using UsageCore.Model;

namespace UsageCore.Tests;

/// <summary>A settings file another program holds: read as none for now, and never saved over.</summary>
public class HeldSettingsTests
{
    private const ProviderId Claude = ProviderId.Claude;

    [Fact]
    public async Task ASaveWhileTheFileIsHeldKeepsWhatWasSet()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows' file locks");
        using var tmp = new TempDir();
        var rate = new ModelRate(1, 1, 1, 1, 1);
        ModelSettings.Save(Claude, "model-a", rate, dataDir: tmp.Path);
        ProjectSettings.SaveName(Claude, "project-a", "Kept", tmp.Path);
        ProjectColorSettings.Save(Claude, "project-a", "#112233", tmp.Path);

        // Together, since each waits half a second before giving up.
        Task[] tries =
        [
            Held(ModelSettings.PathFor(Claude, tmp.Path), () => Assert.Empty(ModelSettings.Load(Claude, tmp.Path).Pricing), () => ModelSettings.Save(Claude, "model-b", rate, dataDir: tmp.Path)),
            Held(ProjectSettings.PathFor(Claude, tmp.Path), () => Assert.Empty(ProjectSettings.Load(Claude, tmp.Path).DisplayNames), () => ProjectSettings.SaveName(Claude, "project-b", "New", tmp.Path)),
            Held(ProjectColorSettings.PathFor(Claude, tmp.Path), () => Assert.Empty(ProjectColorSettings.Load(Claude, tmp.Path)), () => ProjectColorSettings.Save(Claude, "project-b", "#445566", tmp.Path)),
        ];
        await Task.WhenAll(tries);

        Assert.Equal("model-a", Assert.Single(ModelSettings.Load(Claude, tmp.Path).Pricing).Key);
        Assert.Equal("Kept", Assert.Single(ProjectSettings.Load(Claude, tmp.Path).DisplayNames).Value);
        Assert.Equal("#112233", Assert.Single(ProjectColorSettings.Load(Claude, tmp.Path)).Value);
    }

    private static Task Held(string file, Action read, Action save) => Task.Run(() =>
    {
        using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        read();
        Assert.ThrowsAny<IOException>(save);
    });
}
