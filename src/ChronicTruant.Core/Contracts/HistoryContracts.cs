using ChronicTruant.History;

namespace ChronicTruant.Contracts;

/// <summary>Тело запроса на запись: спросили ли по предмету в этот день.</summary>
public record RecordAskRequest(bool Asked, bool? Attended = null);

/// <summary>Запись истории: в такой-то день по такому-то предмету спросили или нет.</summary>
public record AskRecord(Subject Subject, int Day, bool Asked);

/// <summary>Ответ на «что было вчера по предмету»: Day — это вчерашний день.</summary>
public record YesterdayResponse(Subject Subject, int Day, bool Asked);

public static class HistoryRoutes
{
    public const string OpenSemester = "/semesters/open";
    public const string Rule = "/semesters/{semesterId:guid}/subjects/{subject}/rule";
    public static string RuleFor(Guid semesterId, Subject subject) => $"/semesters/{semesterId}/subjects/{subject}/rule";

    public const string Record = "/semesters/{semesterId:guid}/days/{day:int}/subjects/{subject}";
    public const string Yesterday = "/semesters/{semesterId:guid}/subjects/{subject}/yesterday";
    public const string Records = "/semesters/{semesterId:guid}/records";

    public static string RecordFor(Guid semesterId, int day, Subject subject) =>
        $"/semesters/{semesterId}/days/{day}/subjects/{subject}";

    public static string YesterdayFor(Guid semesterId, Subject subject, int today) =>
        $"/semesters/{semesterId}/subjects/{subject}/yesterday?day={today}";

    public static string RecordsFor(Guid semesterId) => $"/semesters/{semesterId}/records";
}
