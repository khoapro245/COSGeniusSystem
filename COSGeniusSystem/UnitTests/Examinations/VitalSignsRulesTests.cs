using COSGeniusSystem.Models;
using COSGeniusSystem.DTOs;
using COSGeniusSystem.Services.Examinations;

namespace COSGeniusSystem.UnitTests.Examinations;

public sealed class VitalSignsRulesTests
{
    [Theory]
    [InlineData("2024-02-29", "2025-02-27", 0)]
    [InlineData("2024-02-29", "2025-02-28", 1)]
    [InlineData("2020-02-29", "2022-02-28", 2)]
    [InlineData("2008-12-04", "2026-12-03", 17)]
    [InlineData("2008-12-04", "2026-12-04", 18)]
    public void AgeOn_UsesCalendarBirthdayAndFeb29ClampsToFeb28(string dob, string examDate, int expected) =>
        Assert.Equal(expected, VitalSignsRules.AgeOn(DateOnly.Parse(dob), DateOnly.Parse(examDate)));

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(5)] [InlineData(12)] [InlineData(18)]
    public void AgeOn_ChangesBandOnBirthday(int years)
    {
        var birth = new DateOnly(2000, 6, 15);
        Assert.Equal(years - 1, VitalSignsRules.AgeOn(birth, birth.AddYears(years).AddDays(-1)));
        Assert.Equal(years, VitalSignsRules.AgeOn(birth, birth.AddYears(years)));
    }

    [Theory]
    [InlineData(29, "Mạch")] [InlineData(30, null)] [InlineData(250, null)] [InlineData(251, "Mạch")]
    [InlineData(null, null)]
    public void PulseInput_EnforcesInclusiveLimits(int? value, string? errorField)
    {
        var error = VitalSignsRules.InputError(new MedicalRecordData { PulseRate = value.HasValue ? (short)value.Value : null });
        Assert.Equal(errorField is not null, error is not null);
        if (errorField is not null) Assert.StartsWith(errorField, error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(4, true)] [InlineData(5, false)] [InlineData(60, false)] [InlineData(61, true)]
    public void RespirationInput_EnforcesInclusiveLimits(short value, bool invalid) =>
        Assert.Equal(invalid, VitalSignsRules.InputError(new MedicalRecordData { RespiratoryRate = value }) is not null);

    [Theory]
    [InlineData("Nhiệt độ", 31.9, true)] [InlineData("Nhiệt độ", 32, false)] [InlineData("Nhiệt độ", 43, false)] [InlineData("Nhiệt độ", 43.1, true)]
    [InlineData("Chiều cao", 40, true)] [InlineData("Chiều cao", 40.1, false)] [InlineData("Chiều cao", 250, false)] [InlineData("Chiều cao", 250.1, true)]
    [InlineData("Cân nặng", 0, true)] [InlineData("Cân nặng", 0.01, false)] [InlineData("Cân nặng", 400, false)] [InlineData("Cân nặng", 400.01, true)]
    [InlineData("SpO₂", 49, true)] [InlineData("SpO₂", 50, false)] [InlineData("SpO₂", 100, false)] [InlineData("SpO₂", 101, true)]
    public void DecimalAndOxygenInput_EnforcesConfiguredLimits(string field, double input, bool invalid)
    {
        var value = (decimal)input;
        var data = field switch
        {
            "Nhiệt độ" => new MedicalRecordData { Temperature = value },
            "Chiều cao" => new MedicalRecordData { HeightCm = value },
            "Cân nặng" => new MedicalRecordData { WeightKg = value },
            "SpO₂" => new MedicalRecordData { SpO2 = value },
            _ => new MedicalRecordData { Temperature = value }
        };
        var error = VitalSignsRules.InputError(data);
        Assert.Equal(invalid, error is not null);
        if (invalid) Assert.StartsWith(field, error, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyOptionalVitals_RemainNullAndPassInputValidation() =>
        Assert.Null(VitalSignsRules.InputError(new MedicalRecordData()));

    [Fact]
    public void MissingBirthDate_HasNoAgeDependentPulseRespirationOrTemperatureAlerts()
    {
        var result = VitalSignsRules.Assess(new Patient(), new DateOnly(2026, 12, 20), new MedicalRecordData
        { PulseRate = 30, RespiratoryRate = 5, Temperature = 32, SpO2 = 93 });
        Assert.Equal("Chưa xác định tuổi", result.AgeGroup);
        Assert.Equal(new[] { "SpO₂" }, result.Alerts.Select(a => a.Field));
    }

    [Theory]
    [InlineData(3, 94, true)] [InlineData(3, 95, false)] [InlineData(3, 140, false)] [InlineData(3, 141, true)]
    [InlineData(10, 79, true)] [InlineData(10, 80, false)] [InlineData(10, 120, false)] [InlineData(10, 121, true)]
    [InlineData(17, 59, true)] [InlineData(17, 60, false)] [InlineData(17, 100, false)] [InlineData(17, 101, true)]
    [InlineData(18, 59, true)] [InlineData(18, 60, false)] [InlineData(18, 100, false)] [InlineData(18, 101, true)]
    public void Pulse_UsesAgeBandInclusiveBoundaries(int age, int pulse, bool warns) =>
        Assert.Equal(warns, Assess(age, new MedicalRecordData { PulseRate = (short)pulse }).Alerts.Any(a => a.Field == "Mạch"));

    [Theory]
    [InlineData(3, 24, true)] [InlineData(3, 25, false)] [InlineData(3, 30, false)] [InlineData(3, 31, true)]
    [InlineData(10, 19, true)] [InlineData(10, 20, false)] [InlineData(10, 25, false)] [InlineData(10, 26, true)]
    [InlineData(17, 14, true)] [InlineData(18, 14, false)]
    public void Respiration_UsesAgeBandInclusiveBoundaries(int age, int value, bool warns) =>
        Assert.Equal(warns, Assess(age, new MedicalRecordData { RespiratoryRate = (short)value }).Alerts.Any(a => a.Field == "Nhịp thở"));

    [Theory]
    [InlineData(10, 35.9, true)] [InlineData(10, 36, false)] [InlineData(10, 37.9, false)] [InlineData(10, 38, true)]
    [InlineData(30, 35.4, true)] [InlineData(30, 35.5, false)] [InlineData(30, 37.5, false)] [InlineData(30, 37.6, true)]
    public void Temperature_UsesPediatricAndAdultReferences(int age, double value, bool warns) =>
        Assert.Equal(warns, Assess(age, new MedicalRecordData { Temperature = (decimal)value }).Alerts.Any(a => a.Field == "Nhiệt độ"));

    [Theory]
    [InlineData(3)] [InlineData(30)]
    public void Spo2_UsesSame94PercentThreshold(int age) =>
        Assert.Single(Assess(age, new MedicalRecordData { SpO2 = 93 }).Alerts);

    private static VitalSignsAssessment Assess(int age, MedicalRecordData data)
    {
        var exam = new DateOnly(2026, 12, 20);
        return VitalSignsRules.Assess(new Patient { DateOfBirth = exam.AddYears(-age) }, exam, data);
    }
}
