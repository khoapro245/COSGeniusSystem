using COSGeniusSystem.Models;
using COSGeniusSystem.DTOs;
using COSGeniusSystem.Commons;

namespace COSGeniusSystem.Services.Examinations;

public sealed record VitalSignAlert(string Field, decimal Value, string Unit, string AgeGroup, int Level, string Reason);
public sealed record VitalSignsAssessment(string AgeGroup, IReadOnlyList<VitalSignAlert> Alerts)
{
    public int? HighestLevel => Alerts.Count == 0 ? null : Alerts.Max(a => a.Level);
}

/// <summary>Software configuration transcribed from the source register documented in docs/vital-sign-validation.md.</summary>
public static class VitalSignsRules
{
    public const decimal HeightWarningMinCm = 50m;
    public const decimal HeightWarningMaxCm = 250m;
    public const decimal HeightUnitCheckBelowCm = 3m;
    public const decimal WeightWarningMinKg = 5m;
    public const decimal WeightWarningMaxKg = 300m;
    public static int? AgeOn(DateOnly? birthDate, DateOnly assessmentDate)
    {
        if (birthDate is null || birthDate > assessmentDate) return null;
        var age = assessmentDate.Year - birthDate.Value.Year;
        if (birthDate.Value.AddYears(age) > assessmentDate) age--;
        return age;
    }

    public static string AgeGroup(int? age) => age switch
    {
        < 3 or null => "Chưa xác định (dưới phạm vi 3 tuổi)",
        < 5 => "3–<5 tuổi",
        < 12 => "5–<12 tuổi",
        < 18 => "12–<18 tuổi",
        _ => "≥18 tuổi"
    };

    public static VitalSignsAssessment Assess(Patient patient, DateOnly assessmentDate, MedicalRecordData values)
    {
        var age = AgeOn(patient.DateOfBirth, assessmentDate);
        var group = AgeGroup(age);
        var alerts = new List<VitalSignAlert>();
        void Add(string field, decimal? value, string unit, int level, string reason)
        { if (value.HasValue) alerts.Add(new(field, value.Value, unit, group, level, reason)); }

        if (age is >= 3 and < 18)
        {
            var p = values.PulseRate;
            if (p == 0) Add("Mạch", 0, "lần/phút", 3, "Giá trị 0 cần xác minh ngay.");
            else if (p.HasValue && (age < 5 ? p < 70 || p > 170 : age < 12 ? p < 60 || p > 160 : p < 40 || p > 150)) Add("Mạch", p, "lần/phút", 3, "Ngoài ngưỡng mức 3 theo nhóm tuổi.");
            else if (p.HasValue && (age < 5 ? p < 80 || p > 150 : age < 12 ? p < 70 || p > 140 : p < 50 || p > 130)) Add("Mạch", p, "lần/phút", 2, "Ngoài ngưỡng mức 2 theo nhóm tuổi.");
            else if (p.HasValue && (age < 5 ? p < 90 || p > 140 : age < 12 ? p < 80 || p > 120 : p < 60 || p > 100)) Add("Mạch", p, "lần/phút", 1, "Ngoài khoảng tham khảo theo nhóm tuổi.");

            var r = values.RespiratoryRate;
            if (r == 0) Add("Nhịp thở", 0, "lần/phút", 3, "Giá trị 0 cần xác minh ngay.");
            else if (r.HasValue && ((age < 5 && (r < 15 || r > 60)) || (age >= 5 && age < 12 && (r < 10 || r > 50)) || (age >= 12 && (r < 5 || r > 40)))) Add("Nhịp thở", r, "lần/phút", 3, "Ngoài ngưỡng mức 3 theo nhóm tuổi.");
            else if (r.HasValue && ((age < 5 && (r < 20 || r > 50)) || (age < 12 && age >= 5 && (r < 15 || r > 35)) || (age >= 12 && (r < 10 || r > 30)))) Add("Nhịp thở", r, "lần/phút", 2, "Ngoài ngưỡng mức 2 theo nhóm tuổi.");
            else if (r.HasValue && ((age < 5 && r > 40) || (age < 12 && age >= 5 && (r < 20 || r > 30)) || (age >= 12 && (r < 15 || r > 20)))) Add("Nhịp thở", r, "lần/phút", 1, "Ngoài khoảng tham khảo theo nhóm tuổi.");
        }
        else if (age >= 18)
        {
            var p=values.PulseRate; if (p == 0) Add("Mạch", 0, "lần/phút", 3, "Giá trị 0 cần xác minh ngay."); else if(p.HasValue && (p<=40||p>=131)) Add("Mạch",p,"lần/phút",3,"Thành phần mạch NEWS2 mức 3."); else if(p.HasValue && p>=111) Add("Mạch",p,"lần/phút",2,"Thành phần mạch NEWS2 mức 2."); else if(p.HasValue && (p<=50||p>=91)) Add("Mạch",p,"lần/phút",1,"Thành phần mạch NEWS2 mức 1.");
            var r=values.RespiratoryRate; if(r==0) Add("Nhịp thở",0,"lần/phút",3,"Giá trị 0 cần xác minh ngay."); else if(r.HasValue&&(r<=8||r>=25)) Add("Nhịp thở",r,"lần/phút",3,"Thành phần nhịp thở NEWS2 mức 3."); else if(r.HasValue&&r>=21) Add("Nhịp thở",r,"lần/phút",2,"Thành phần nhịp thở NEWS2 mức 2."); else if(r.HasValue&&r<=11) Add("Nhịp thở",r,"lần/phút",1,"Thành phần nhịp thở NEWS2 mức 1.");
        }

        var t=values.Temperature;
        if(t.HasValue)
        {
            if(t<35) Add("Nhiệt độ",t,"°C",3,"Dưới 35°C, cảnh báo ưu tiên cao hạ thân nhiệt.");
            else if(age is >=3 and <5 && t<36) Add("Nhiệt độ",t,"°C",3,"Trẻ 3–<5 tuổi dưới 36°C; kiểm tra lại và đánh giá ngay.");
            else if(age is >=5 and <18 && t<36) Add("Nhiệt độ",t,"°C",1,"Nhiệt độ thấp theo cấu hình đề xuất; kiểm tra lại.");
            if(age is >=3 and <18 && t>=38) Add("Nhiệt độ",t,"°C",1,"Từ 38°C: cảnh báo sốt; đánh giá triệu chứng kèm theo.");
            if(age>=18) { if(t<=35) Add("Nhiệt độ",t,"°C",3,"Thành phần nhiệt độ NEWS2 mức 3."); else if(t<=36 || t>38 && t<=39) Add("Nhiệt độ",t,"°C",1,"Thành phần nhiệt độ NEWS2 mức 1."); else if(t>=39.1m) Add("Nhiệt độ",t,"°C",2,"Thành phần nhiệt độ NEWS2 mức 2."); }
            if(t>=50) Add("Nhiệt độ",t,"°C",3,"Giá trị cần xác minh nghi sai dấu thập phân/đơn vị.");
        }
        var o=values.SpO2; if(o.HasValue) { if(o==0) Add("SpO₂",o,"%",3,"Giá trị 0 cần xác minh; không xem là máy không đọc được."); else if(age is >=3 and <18 && o<90 || age>=18 && o<=92) Add("SpO₂",o,"%",3,"SpO₂ ở ngưỡng ưu tiên cao theo nhóm tuổi."); else if(age is >=3 and <18 && o<95 || age>=18 && o<=94) Add("SpO₂",o,"%",1,"SpO₂ thấp theo nhóm tuổi."); }
        if (age >= 3 && values.HeightCm.HasValue && (values.HeightCm < HeightWarningMinCm || values.HeightCm > HeightWarningMaxCm))
            Add("Chiều cao", values.HeightCm, "cm", 1, ExaminationMessages.HeightOutOfCheckRange + (values.HeightCm < HeightUnitCheckBelowCm ? " " + ExaminationMessages.HeightPossibleMeterUnit : string.Empty));
        if (age >= 3 && values.WeightKg.HasValue && (values.WeightKg < WeightWarningMinKg || values.WeightKg > WeightWarningMaxKg))
            Add("Cân nặng", values.WeightKg, "kg", 1, ExaminationMessages.WeightOutOfCheckRange);
        return new(group, alerts);
    }
}
