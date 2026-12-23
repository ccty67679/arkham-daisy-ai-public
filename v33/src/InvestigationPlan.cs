namespace LocalCompanion;

internal static class InvestigationPlan
{
    // Thresholds fitted on six archived Gathering seeds. See validation/调查投入训练.md.
    internal const int DeductionMin = 2, PerceptionMax = 1, KeepMin = 2;

    internal static string Choose(int margin,int usefulClues,bool deduction,bool perception,
        int deductionMin = DeductionMin,int perceptionMax = PerceptionMax,int keepMin = KeepMin)
    {
        if (usefulClues >= 2 && deduction && margin >= deductionMin) return "01039";
        if (usefulClues > 0 && perception && margin >= -1 && margin <= perceptionMax) return "01090";
        if (usefulClues == 1 && (deduction || perception) && margin >= keepMin) return "start";
        return "";
    }
}
