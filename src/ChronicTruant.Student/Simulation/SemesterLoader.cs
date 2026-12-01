using System.Net;
using System.Net.Http.Json;
using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.Student.Teachers;
using ChronicTruant.StudentStrategy;
using Microsoft.Extensions.Options;

namespace ChronicTruant.Simulation;

public class SemesterLoader(HttpClient historyClient, ITeacherClient teachers, IOptions<SimulationOptions> options)
{
    public async Task<SemesterSession> OpenAsync(CancellationToken cancellationToken)
    {
        SimulationOptions config = options.Value;
        using var response = await historyClient.PostAsJsonAsync(HistoryRoutes.OpenSemester,
            new OpenSemesterRequest(config.StartMode, config.GetSemesterParameters()), cancellationToken);
        await response.EnsureSuccessAsync(cancellationToken);
        var saved = await response.Content.ReadFromJsonAsync<SemesterSnapshot>(cancellationToken)
            ?? throw new HttpRequestException("История не вернула семестр.", null, HttpStatusCode.BadGateway);

        StudentHistory history = new();
        foreach (var lesson in saved.Lessons)
        {
            bool? observed = lesson.Attended || lesson.Asked ? lesson.Asked : null;
            history.AddDay(lesson.Day, lesson.Subject, lesson.Attended, observed);
        }

        SemesterParameters rules = saved.Parameters;
        var strategy = new RuleGuessingStrategy(rules.RandomRuleAskProbability, rules.MaxSkipRisk);
        var simulator = new DaySimulator(saved.Id, teachers, strategy, history, rules);
        var runner = new SimulationRunner(simulator, saved.CompletedDays, saved.TotalPleasure);
        return new SemesterSession(saved.Id, runner, rules.SemesterDays, saved.Resumed ? saved.CompletedDays : null);
    }
}
