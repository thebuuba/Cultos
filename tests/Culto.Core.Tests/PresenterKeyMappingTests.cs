using Culto.Core;
using Xunit;

public class PresenterKeyMappingTests
{
    [Fact]
    public void AutoModeAcceptsPageAndArrowKeysAndOptionalBlackout()
    {
        Assert.Equal(PresenterAction.Next, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkPageDown, PresenterKeyMode.Auto, false));
        Assert.Equal(PresenterAction.Previous, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkPageUp, PresenterKeyMode.Auto, false));
        Assert.Equal(PresenterAction.Next, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkRight, PresenterKeyMode.Auto, false));
        Assert.Equal(PresenterAction.Previous, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkLeft, PresenterKeyMode.Auto, false));
        Assert.Equal(PresenterAction.Next, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkDown, PresenterKeyMode.Auto, false));
        Assert.Equal(PresenterAction.Previous, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkUp, PresenterKeyMode.Auto, false));
        Assert.Equal(PresenterAction.None, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkB, PresenterKeyMode.Auto, false));
        Assert.Equal(PresenterAction.Blackout, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkB, PresenterKeyMode.Auto, true));
        Assert.Equal(PresenterAction.Blackout, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkPeriod, PresenterKeyMode.Auto, true));
    }

    [Fact]
    public void SpecificModesRestrictToTheirConfiguredKeyPair()
    {
        Assert.Equal(PresenterAction.Next, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkRight, PresenterKeyMode.HorizontalArrows, false));
        Assert.Equal(PresenterAction.None, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkPageDown, PresenterKeyMode.HorizontalArrows, false));
        Assert.Equal(PresenterAction.Next, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkPageDown, PresenterKeyMode.PageKeys, false));
        Assert.Equal(PresenterAction.None, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkRight, PresenterKeyMode.PageKeys, false));
        Assert.Equal(PresenterAction.Next, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkDown, PresenterKeyMode.VerticalArrows, false));
        Assert.Equal(PresenterAction.Previous, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkUp, PresenterKeyMode.VerticalArrows, false));
        Assert.Equal(PresenterAction.None, PresenterKeyMapping.Resolve(PresenterKeyMapping.VkLeft, PresenterKeyMode.VerticalArrows, false));
    }

    [Fact]
    public void ParsesLegacySettingsAndDescribesKeys()
    {
        Assert.Equal(PresenterKeyMode.Auto, PresenterKeyMapping.ParseMode(null, false));
        Assert.Equal(PresenterKeyMode.HorizontalArrows, PresenterKeyMapping.ParseMode(null, true));
        Assert.Equal(PresenterKeyMode.VerticalArrows, PresenterKeyMapping.ParseMode("VerticalArrows", false));
        Assert.Equal(PresenterKeyMode.PageKeys, PresenterKeyMapping.SuggestMode(PresenterKeyMapping.VkPageDown));
        Assert.Contains("Av Pág", PresenterKeyMapping.DescribeKey(PresenterKeyMapping.VkPageDown));
    }
}
