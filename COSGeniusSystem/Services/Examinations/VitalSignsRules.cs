using COSGeniusSystem.Models;
using COSGeniusSystem.DTOs;

namespace COSGeniusSystem.Services.Examinations;

public sealed record VitalSignAlert(string Field, decimal Value, string Unit, string AgeGroup, int Level, string Reason);
public sealed record VitalSignsAssessment(string AgeGroup, IReadOnlyList<VitalSignAlert> Alerts);

/// <summary>GENIUS software reference configuration, version 1, based on the user supplied PCCM extract.</summary>
public static class VitalSignsRules
{
    public const decimal PulseMin = 30, PulseMax = 250, TemperatureMin = 32, TemperatureMax = 43;
    public const decimal RespiratoryMin = 5, RespiratoryMax = 60, HeightExclusiveMin = 40, HeightMax = 250;
    public const decimal WeightExclusiveMin = 0, WeightMax = 400, SpO2Min = 50, SpO2Max = 100;

    public static string? InputError(MedicalRecordData data)
    {
        static bool Fraction(decimal? value, int digits) => !value.HasValue || decimal.Round(value.Value, digits) == value.Value;
        if (data.PulseRate is { } p && (p < PulseMin || p > PulseMax)) return "Mạch phải nằm trong phạm vi nhập liệu cho phép.";
        if (data.Temperature is { } t && (t < TemperatureMin || t > TemperatureMax)) return "Nhiệt độ phải nằm trong phạm vi nhập liệu cho phép.";
        if (data.RespiratoryRate is { } r && (r < RespiratoryMin || r > RespiratoryMax)) return "Nhịp thở phải nằm trong phạm vi nhập liệu cho phép.";
        if (data.HeightCm is { } h && (h <= HeightExclusiveMin || h > HeightMax)) return "Chiều cao phải nằm trong phạm vi nhập liệu cho phép.";
        if (data.WeightKg is { } w && (w <= WeightExclusiveMin || w > WeightMax)) return "Cân nặng phải nằm trong phạm vi nhập liệu cho phép.";
        if (data.SpO2 is { } o && (o < SpO2Min || o > SpO2Max)) return "SpO₂ phải nằm trong phạm vi nhập liệu cho phép.";
        if (!Fraction(data.Temperature, 1)) return "Nhiệt độ phải có tối đa một chữ số thập phân.";
        if (!Fraction(data.HeightCm, 1)) return "Chiều cao phải có tối đa một chữ số thập phân.";
        if (!Fraction(data.WeightKg, 2)) return "Cân nặng phải có tối đa hai chữ số thập phân.";
        if (data.SpO2 is { } oxygen && oxygen != decimal.Truncate(oxygen)) return "SpO₂ phải là số nguyên.";
        return null;
    }

    public static int? AgeOn(DateOnly? birthDate, DateOnly assessmentDate)
    {
        if (birthDate is null || birthDate > assessmentDate) return null;
        var age = assessmentDate.Year - birthDate.Value.Year;
        var anniversaryMonth = birthDate.Value.Month;
        var anniversaryDay = birthDate.Value.Day;
        if (anniversaryMonth == 2 && anniversaryDay == 29 && !DateTime.IsLeapYear(assessmentDate.Year)) anniversaryDay = 28;
        if (assessmentDate.Month < anniversaryMonth || assessmentDate.Month == anniversaryMonth && assessmentDate.Day < anniversaryDay) age--;
        return age;
    }

    public static string AgeGroup(int? age) => age switch
    {
        null => "Chưa xác định tuổi",
        < 1 => "<1 tuổi",
        < 2 => "1–<2 tuổi",
        < 5 => "2–<5 tuổi",
        < 12 => "5–<12 tuổi",
        < 18 => "12–<18 tuổi",
        _ => "≥18 tuổi"
    };

    public static VitalSignsAssessment Assess(Patient patient, DateOnly assessmentDate, MedicalRecordData values)
    {
        var age = AgeOn(patient.DateOfBirth, assessmentDate);
        var group = AgeGroup(age);
        var alerts = new List<VitalSignAlert>();
        void Add(string field, decimal value, string unit, bool low) => alerts.Add(new(field, value, unit, group, 1, $"{field} {(low ? "thấp hơn" : "cao hơn")} khoảng thông thường."));
        (decimal Low, decimal High)? pulse = age switch { < 1 => (110,160), < 2 => (100,150), < 5 => (95,140), < 12 => (80,120), < 18 => (60,100), >= 18 => (60,100), _ => null };
        (decimal Low, decimal High)? respiration = age switch { < 1 => (30,40), < 2 => (25,35), < 5 => (25,30), < 12 => (20,25), < 18 => (15,20), >= 18 => (12,20), _ => null };
        if (pulse is { } p && values.PulseRate is { } pv) { if (pv < p.Low) Add("Mạch", pv, "lần/phút", true); else if (pv > p.High) Add("Mạch", pv, "lần/phút", false); }
        if (respiration is { } r && values.RespiratoryRate is { } rv) { if (rv < r.Low) Add("Nhịp thở", rv, "lần/phút", true); else if (rv > r.High) Add("Nhịp thở", rv, "lần/phút", false); }
        if (age.HasValue && values.Temperature is { } t) { var lo = age < 18 ? 36m : 35.5m; var hi = age < 18 ? 37.9m : 37.5m; if (t < lo) Add("Nhiệt độ", t, "°C", true); else if (t > hi) Add("Nhiệt độ", t, "°C", false); }
        if (values.SpO2 is { } o && o < 94) Add("SpO₂", o, "%", true);
        return new(group, alerts);
    }
}
