using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public class AutoMuteTests
{
    private static Dictionary<int, bool> Step(AutoMuteState state, bool away, params (int Id, bool Muted)[] clients) =>
        state.Next(clients.Select(c => c.Id).ToHashSet(), clients.ToDictionary(c => c.Id, c => c.Muted), _ => away);

    [Fact]
    public void MutesOnLeavingAndUnmutesOnReturn()
    {
        var state = new AutoMuteState(false);
        Assert.Empty(Step(state, false, (1, false)));
        Assert.Equal(new() { [1] = true }, Step(state, true, (1, false)));
        Assert.True(state.Pending);
        Assert.Empty(Step(state, true, (1, true)));
        Assert.Equal(new() { [1] = false }, Step(state, false, (1, true)));
        Assert.False(state.Pending);
    }

    [Fact]
    public void LeavesTheUsersOwnChoiceAlone()
    {
        var state = new AutoMuteState(false);
        Assert.Empty(Step(state, true, (1, true)));
        Assert.Empty(Step(state, false, (1, true)));
        Step(state, true, (2, false));
        // Uzaktayken karıştırıcıdan sesi elle açarsa yeniden kapatılmaz.
        Assert.Empty(Step(state, true, (2, false)));
        Assert.Empty(Step(state, false, (2, false)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RobloxClosedWhileMutedIsUnmutedNextTime(bool restartPieStrap)
    {
        var state = new AutoMuteState(false);
        Step(state, true, (1, false));
        Assert.Empty(Step(state, true));
        Assert.True(state.Pending);
        if (restartPieStrap) state = new AutoMuteState(state.Pending);
        Assert.Equal(new() { [2] = false }, Step(state, false, (2, true)));
        Assert.False(state.Pending);
    }

    [Fact]
    public void OnlyTheClientInFrontKeepsItsSound()
    {
        var state = new AutoMuteState(false);
        var changes = state.Next(new HashSet<int> { 1, 2 }, new Dictionary<int, bool> { [1] = false, [2] = false }, id => id != 2);
        Assert.Equal(new() { [1] = true }, changes);
    }

    [Theory]
    // selected, signedIn, lastSeen, yeni seçim, geçilecek hesap
    [InlineData("alt", "main", null, "alt", "alt")] // güncellemeden sonraki ilk bakış: seçim korunur
    [InlineData("alt", "main", "main", "alt", "alt")] // karttan seçildi, henüz oynanmadı
    [InlineData("alt", "Alt", "main", "alt", null)] // seçilen hesapla açıldı
    [InlineData("alt", "main", "alt", "main", null)] // hesap Roblox'un içinden değiştirildi
    [InlineData("alt", "stranger", "alt", null, null)] // kayıtlı olmayan hesaba geçildi
    [InlineData("alt", null, "alt", "alt", "alt")] // Roblox'ta oturum yok
    [InlineData(null, "main", "main", null, null)]
    [InlineData("removed", "main", "main", "removed", null)]
    public void SelectedAccountIsTheOneThatOpens(string? selected, string? signedIn, string? lastSeen, string? expected, string? switchTo)
    {
        string[] saved = ["main", "alt"];
        var now = RobloxAccount.Selection(selected, saved, signedIn, lastSeen);
        Assert.Equal(expected, now);
        Assert.Equal(switchTo, RobloxAccount.NeedsSwitch(now, saved, signedIn));
    }

    [Fact]
    public void LateSignInFileDoesNotUndoANewerSelection()
    {
        string[] saved = ["main", "alt"];
        // "alt" PieStrap'ten açıldı, sonra "main" seçildi; Roblox "alt" adını dosyaya ancak şimdi yazdı.
        Assert.Equal("main", RobloxAccount.Selection("main", saved, "alt", "main", "alt"));
        Assert.Equal("alt", RobloxAccount.Selection("main", saved, "alt", "main", "main"));
    }

    [Theory]
    [InlineData("{\"Username\":\"Builder\",\"UserId\":\"1\"}", "Builder")]
    [InlineData("{\"Username\":\"\"}", null)]
    [InlineData("{\"Username\":5}", null)]
    [InlineData("[]", null)]
    [InlineData("{broken", null)]
    public void ReadsTheSignedInRobloxName(string json, string? expected)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, json);
            Assert.Equal(expected, RobloxAccount.ReadName(file));
        }
        finally { File.Delete(file); }
        Assert.Null(RobloxAccount.ReadName(file));
    }
}
