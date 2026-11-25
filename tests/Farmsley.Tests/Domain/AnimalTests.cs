using Farmsley.Web.Domain;

namespace Farmsley.Tests.Domain;

public class AnimalTests
{
    [Fact]
    public void DisplayName_IsTagWhenUnnamed()
    {
        Assert.Equal("A123", new Animal { TagNumber = "A123" }.DisplayName);
        Assert.Equal("A123", new Animal { TagNumber = "A123", Name = "  " }.DisplayName);
    }

    [Fact]
    public void DisplayName_IncludesName()
    {
        Assert.Equal("A123 (Daisy)", new Animal { TagNumber = "A123", Name = "Daisy" }.DisplayName);
    }

    [Theory]
    [InlineData(AnimalClass.Cow, null, "Cow")]
    [InlineData(AnimalClass.Steer, null, "Steer")]
    [InlineData(AnimalClass.Calf, null, "Calf – ?")]
    [InlineData(AnimalClass.Calf, CalfType.Heifer, "Calf – Heifer")]
    [InlineData(AnimalClass.Calf, CalfType.Steer, "Calf – Steer")]
    public void ClassDisplay_ShowsCalfType(AnimalClass animalClass, CalfType? calfType, string expected)
    {
        Assert.Equal(expected, new Animal { Class = animalClass, CalfType = calfType }.ClassDisplay);
    }

    [Theory]
    [InlineData(AnimalClass.Cow, true)]
    [InlineData(AnimalClass.Heifer, true)]
    [InlineData(AnimalClass.Bull, false)]
    [InlineData(AnimalClass.Steer, false)]
    [InlineData(AnimalClass.Calf, false)]
    public void CanBePregnant_OnlyCowsAndHeifers(AnimalClass animalClass, bool expected)
    {
        Assert.Equal(expected, new Animal { Class = animalClass }.CanBePregnant);
    }
}
