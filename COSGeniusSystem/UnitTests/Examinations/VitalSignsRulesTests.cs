using COSGeniusSystem.Models;
using COSGeniusSystem.DTOs;
using COSGeniusSystem.Services.Examinations;

namespace COSGeniusSystem.UnitTests.Examinations;

public sealed class VitalSignsRulesTests
{
    [Theory]
    [InlineData("2023-12-04", "2026-12-03", 2)]
    [InlineData("2023-12-04", "2026-12-04", 3)]
    [InlineData("2021-12-04", "2026-12-03", 4)]
    [InlineData("2021-12-04", "2026-12-04", 5)]
    [InlineData("2014-12-04", "2026-12-03", 11)]
    [InlineData("2014-12-04", "2026-12-04", 12)]
    [InlineData("2008-12-04", "2026-12-03", 17)]
    [InlineData("2008-12-04", "2026-12-04", 18)]
    public void AgeOn_UsesActualBirthday(string dob, string examDate, int expected) =>
        Assert.Equal(expected, VitalSignsRules.AgeOn(DateOnly.Parse(dob), DateOnly.Parse(examDate)));

    [Fact]
    public void MissingBirthDate_DoesNotDefaultToAdultGroup() =>
        Assert.Equal("Chưa xác định (dưới phạm vi 3 tuổi)", VitalSignsRules.AgeGroup(VitalSignsRules.AgeOn(null, new DateOnly(2026, 12, 4))));

    [Theory]
    [InlineData(69, 3)] [InlineData(70, 2)] [InlineData(79, 2)] [InlineData(80, 1)]
    [InlineData(89, 1)] [InlineData(90, 0)] [InlineData(140, 0)] [InlineData(141, 1)]
    [InlineData(150, 1)] [InlineData(151, 2)] [InlineData(170, 2)] [InlineData(171, 3)]
    public void PediatricPulse_Boundaries_AgeThreeToFour(int value, int level)
    {
        var patient = new Patient { DateOfBirth = new DateOnly(2022, 1, 1) };
        var result = VitalSignsRules.Assess(patient, new DateOnly(2025, 1, 1), new MedicalRecordData { PulseRate = (short)value });
        Assert.Equal(level, result.HighestLevel ?? 0);
    }

    [Theory]
    [InlineData(30d, 3)] [InlineData(34.9d, 3)] [InlineData(35d, 3)] [InlineData(35.9d, 3)]
    [InlineData(36d, 0)] [InlineData(37.9d, 0)] [InlineData(38d, 1)]
    public void Temperature_AgeThreeToFour(double value, int level)
    {
        var patient = new Patient { DateOfBirth = new DateOnly(2022, 1, 1) };
        var result = VitalSignsRules.Assess(patient, new DateOnly(2025, 1, 1), new MedicalRecordData { Temperature = (decimal)value });
        Assert.Equal(level, result.HighestLevel ?? 0);
    }

    [Theory]
    [InlineData(3, 49.9, true)] [InlineData(3, 50, false)] [InlineData(3, 250, false)] [InlineData(3, 250.1, true)]
    [InlineData(4, 49.9, true)] [InlineData(5, 49.9, true)] [InlineData(12, 250.1, true)] [InlineData(18, 250.1, true)]
    public void HeightThresholds_AreConsistentAcrossAgeGroups(int age, double height, bool expectedAlert)
    {
        var patient = new Patient { DateOfBirth = new DateOnly(2026 - age, 1, 1) };
        var assessment = new DateOnly(2026, 1, 1);
        var result = VitalSignsRules.Assess(patient, assessment, new MedicalRecordData { HeightCm = (decimal)height });
        Assert.Equal(expectedAlert, result.Alerts.Any(a => a.Field == "Chiều cao"));
    }

    [Theory]
    [InlineData(3, 4.99, true)] [InlineData(3, 5, false)] [InlineData(3, 300, false)] [InlineData(3, 300.01, true)]
    [InlineData(4, 4.99, true)] [InlineData(5, 4.99, true)] [InlineData(12, 300.01, true)] [InlineData(18, 300.01, true)]
    public void WeightThresholds_UseSchemaPrecisionAndAreConsistentAcrossAgeGroups(int age, double weight, bool expectedAlert)
    {
        var patient = new Patient { DateOfBirth = new DateOnly(2026 - age, 1, 1) };
        var result = VitalSignsRules.Assess(patient, new DateOnly(2026, 1, 1), new MedicalRecordData { WeightKg = (decimal)weight });
        Assert.Equal(expectedAlert, result.Alerts.Any(a => a.Field == "Cân nặng"));
    }

    [Theory]
    [InlineData(1)] [InlineData(1.65)]
    public void HeightBelowThreeCm_IsWarnedWithoutConversion(double height)
    {
        var patient = new Patient { DateOfBirth = new DateOnly(2022, 1, 1) };
        var alert = Assert.Single(VitalSignsRules.Assess(patient, new DateOnly(2025, 1, 1), new MedicalRecordData { HeightCm = (decimal)height }).Alerts);
        Assert.Equal((decimal)height, alert.Value);
        Assert.Contains("đơn vị mét", alert.Reason);
    }

    [Fact]
    public void BothMeasurementsOutsideThresholds_AreReturnedTogether_AndNoNormalLabelIsAdded()
    {
        var patient = new Patient { DateOfBirth = new DateOnly(2000, 1, 1) };
        var result = VitalSignsRules.Assess(patient, new DateOnly(2026, 1, 1), new MedicalRecordData { HeightCm = 30, WeightKg = 301 });
        Assert.Equal(2, result.Alerts.Count);
        Assert.DoesNotContain(result.Alerts, a => a.Reason.Contains("bình thường", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Alerts, a => a.Field == "Chiều cao");
        Assert.Contains(result.Alerts, a => a.Field == "Cân nặng");
    }
}
