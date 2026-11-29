using Farmsley.Web.Domain;

namespace Farmsley.Tests.Domain;

public class HealthRecordTests
{
    private static readonly DateOnly TreatedOn = new(2026, 11, 1);

    [Fact]
    public void WithholdingUntil_AddsDaysToTreatmentDate()
    {
        var record = new HealthRecord { Date = TreatedOn, WithholdingDays = 28 };

        Assert.Equal(new DateOnly(2026, 11, 29), record.WithholdingUntil);
    }

    [Fact]
    public void IsInWithholding_TrueUntilTheClearDate()
    {
        var record = new HealthRecord { Date = TreatedOn, WithholdingDays = 28 };

        Assert.True(record.IsInWithholding(TreatedOn));
        Assert.True(record.IsInWithholding(new DateOnly(2026, 11, 28)));
        Assert.False(record.IsInWithholding(new DateOnly(2026, 11, 29)));
    }

    [Fact]
    public void IsInWithholding_FalseWhenNoWithholdingPeriod()
    {
        var record = new HealthRecord { Date = TreatedOn, WithholdingDays = 0 };

        Assert.False(record.IsInWithholding(TreatedOn));
    }

    [Theory]
    [InlineData(HealthRecordType.VetVisit, "Vet visit")]
    [InlineData(HealthRecordType.Drench, "Drench")]
    public void Type_HasAFriendlyName(HealthRecordType type, string expected)
    {
        Assert.Equal(expected, type.DisplayName());
    }
}
