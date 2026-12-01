namespace ChronicTruant;

public static class SemesterRules
{
    public static bool IsExpelled(bool attended, bool asked) => !attended && asked;

    public static bool IsFinished(int day, int semesterDays, bool expelled) =>
        expelled || (semesterDays > 0 && day >= semesterDays);

    public static int TotalAfterDay(int previousTotal, int dayPleasure, bool expelled) =>
        expelled ? 0 : previousTotal + dayPleasure;
}
