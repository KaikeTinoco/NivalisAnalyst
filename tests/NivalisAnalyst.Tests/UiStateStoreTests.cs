using NivalisAnalyst.Core.Cache;
using Xunit;

namespace NivalisAnalyst.Tests;

public class UiStateStoreTests
{
    [Fact]
    public void SaveAndLoad_PersistsModeTabEntitiesAndScrollPositions()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"nivalis_analyst_uistate_{Guid.NewGuid():N}.json");
        try
        {
            var store = new UiStateStore(tempFile);
            store.Save(new UiStateSnapshot
            {
                GreenhouseMode = true,
                ActiveTab = 2,
                LastVenueName = "Ramen Noir",
                LastGreenhouseName = "Greenhouse 2B (Docks)",
                OverviewScroll = 0.42f,
                ReviewsScroll = 0.75f,
                AiScroll = 0.15f,
                ThemeName = "Emerald",
                PanelOffsetX = 120f,
                PanelOffsetY = -45f
            });

            var loaded = store.Load();

            Assert.True(loaded.GreenhouseMode);
            Assert.Equal(2, loaded.ActiveTab);
            Assert.Equal("Ramen Noir", loaded.LastVenueName);
            Assert.Equal("Greenhouse 2B (Docks)", loaded.LastGreenhouseName);
            Assert.Equal(0.42f, loaded.OverviewScroll, 2);
            Assert.Equal(0.75f, loaded.ReviewsScroll, 2);
            Assert.Equal(0.15f, loaded.AiScroll, 2);
            Assert.Equal("Emerald", loaded.ThemeName);
            Assert.Equal(120f, loaded.PanelOffsetX, 1);
            Assert.Equal(-45f, loaded.PanelOffsetY, 1);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void Load_ReturnsSafeDefaultsWhenMissingOrCorrupted()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.json");
        Assert.Equal(new UiStateSnapshot(), new UiStateStore(missing).Load());

        string corrupt = Path.Combine(Path.GetTempPath(), $"corrupt_{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(corrupt, "{not valid json!!!");
            var loaded = new UiStateStore(corrupt).Load();
            Assert.False(loaded.GreenhouseMode);
            Assert.Equal(0, loaded.ActiveTab);
            Assert.Equal(1f, loaded.OverviewScroll);
        }
        finally
        {
            if (File.Exists(corrupt)) File.Delete(corrupt);
        }
    }
}
