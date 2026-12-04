using System;

namespace attempt_service.Features.Helpers;


public static class IeltsBandConverter
{
    // Approximate Academic Reading conversion based on correct answers (0..40)
    // Note: Real IELTS uses equating; this is a commonly used approximation.
    public static decimal FromAcademicReading(int correctOutOf40)
    {
        var c = Math.Clamp(correctOutOf40, 0, 40);
        return c switch
        {
            >= 39 => 9.0m,
            >= 37 => 8.5m,
            >= 35 => 8.0m,
            >= 33 => 7.5m,
            >= 30 => 7.0m,
            >= 27 => 6.5m,
            >= 23 => 6.0m,
            >= 19 => 5.5m,
            >= 15 => 5.0m,
            >= 13 => 4.5m,
            >= 10 => 4.0m,
            >= 8 => 3.5m,
            >= 6 => 3.0m,
            >= 4 => 2.5m,
            >= 2 => 2.0m,
            >= 1 => 1.0m,
            _ => 0.0m
        };
    }

    public static decimal FromAcademicListening(int correctOutOf40)
    {
        var c = Math.Clamp(correctOutOf40, 0, 40);
        return c switch
        {
            >= 39 => 9.0m,
            >= 37 => 8.5m,
            >= 35 => 8.0m,
            >= 32 => 7.5m,
            >= 30 => 7.0m,
            >= 26 => 6.5m,
            >= 23 => 6.0m,
            >= 18 => 5.5m,
            >= 16 => 5.0m,
            >= 13 => 4.5m,
            >= 11 => 4.0m,
            >= 8 => 3.5m,
            >= 6 => 3.0m,
            >= 4 => 2.5m,
            >= 1 => 2.0m,
            _ => 0.0m
        };
    }

    public static decimal FromAcademicReadingScaled(int correct, int total)
    {
        if (total <= 0) return 0m;
        var scaled = (int)Math.Round((decimal)correct / total * 40m, MidpointRounding.AwayFromZero);
        return FromAcademicReading(scaled);
    }

    public static decimal FromAcademicListeningScaled(int correct, int total)
    {
        if (total <= 0) return 0m;
        var scaled = (int)Math.Round((decimal)correct / total * 40m, MidpointRounding.AwayFromZero);
        return FromAcademicListening(scaled);
    }

    // Reading/Listening award 1 point per question, so ScaledScore (0..100) equals the
    // correct-answer percentage. Convert it to the same band the detail endpoint reports.
    public static decimal FromScaledPercent(decimal scaledPercent, bool isListening = false)
    {
        var scaled = (int)Math.Round(Math.Clamp(scaledPercent, 0m, 100m) / 100m * 40m, MidpointRounding.AwayFromZero);
        return isListening ? FromAcademicListening(scaled) : FromAcademicReading(scaled);
    }

    // Official IELTS half-band rounding:
    // < .25 -> .0, .25..<.75 -> .5, >= .75 -> next .0
    public static decimal RoundHalfBand(decimal value)
    {
        var clamped = Math.Clamp(value, 0m, 9m);
        var floor = Math.Floor(clamped);
        var frac = clamped - floor;
        if (frac < 0.25m) return floor;
        if (frac < 0.75m) return floor + 0.5m;
        return floor + 1.0m;
    }
}

