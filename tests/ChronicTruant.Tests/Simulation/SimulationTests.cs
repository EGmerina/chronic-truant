using ChronicTruant.History;
using ChronicTruant.Simulation;
using ChronicTruant.StudentStrategy;
using ChronicTruant.Teachers;
using ChronicTruant.Tests.Fakes;
using ChronicTruant.Writer;
using Microsoft.Extensions.Options;

namespace ChronicTruant.Tests;

public class SimulationTests
{
    private static readonly Subject[] Subjects = HistoryBuilder.Subjects;
    private static readonly SimulationOptions DefaultOptions = new();

    [Theory]
    [InlineData(true, false, 1, false, false)]
    [InlineData(true, true, 1, false, true)]
    [InlineData(false, false, 2, false, null)]
    [InlineData(false, true, 0, true, true)]
    public async Task SingleLesson_AllAttendanceAndQuestionCombinations(
        bool attended,
        bool asked,
        int expectedPleasure,
        bool expectedExpelled,
        bool? expectedHistory)
    {
        // На одну пару (матанализ) влияет решение, на остальные студент ходит и его не спрашивают.
        bool[] decisions = AllSubjects(attend: true);
        decisions[(int)Subject.Calculus] = attended;

        LocalTeacherClient teachers = CreateTeachers(subject =>
            subject == Subject.Calculus && asked ? new AskOnDaysRule(1) : new AskOnDaysRule());
        StudentHistory history = new();

        DayResult result = await CreateSimulator(teachers, new FixedStrategy(decisions), history)
            .SimulateAsync(1, CancellationToken.None);

        Assert.Equal(expectedPleasure, result.Pleasure);
        Assert.Equal(expectedExpelled, result.Expelled);
        Assert.Equal(expectedExpelled ? Subject.Calculus : null, result.ExpelledSubject);
        Assert.Equal(attended, history.Attended(1, Subject.Calculus));
        Assert.Equal(expectedHistory, history.WasAsked(1, Subject.Calculus));
    }

    [Fact]
    public async Task EachLesson_SendsStudentDecisionToTeacherOfThatSubject()
    {
        bool[] decisions = [true, false, true, false, true, false];
        LocalTeacherClient teachers = CreateTeachers(_ => new AskOnDaysRule());

        await CreateSimulator(teachers, new FixedStrategy(decisions), new StudentHistory())
            .SimulateAsync(1, CancellationToken.None);

        Assert.Equal(
            Subjects.Select((subject, i) => (subject, 1, decisions[i])),
            teachers.Calls);
    }

    [Fact]
    public async Task SkippingEverythingSafely_GivesPiePlusSixSkips()
    {
        LocalTeacherClient teachers = CreateTeachers(_ => new AskOnDaysRule());

        DayResult result = await CreateSimulator(teachers, new FixedStrategy(AllSubjects(false)), new StudentHistory())
            .SimulateAsync(1, CancellationToken.None);

        Assert.Equal(DefaultOptions.PiePleasure + Subjects.Length * DefaultOptions.SkipPleasure, result.Pleasure);
    }

    [Fact]
    public async Task Expulsion_StopsCallingRemainingTeachersOfTheDay()
    {
        LocalTeacherClient teachers = CreateTeachers(subject =>
            subject == Subject.Calculus ? new AskOnDaysRule(1) : new AskOnDaysRule());

        DayResult result = await CreateSimulator(teachers, new FixedStrategy(AllSubjects(false)), new StudentHistory())
            .SimulateAsync(1, CancellationToken.None);

        Assert.True(result.Expelled);
        Assert.Equal([Subject.Calculus], teachers.Calls.Select(call => call.Subject));
    }

    [Fact]
    public async Task YesterdayState_IsUpdatedBetweenDays()
    {
        // Матанализ спрашивают в 1-й и 3-й день; остальные повторяют вчерашний матанализ.
        LocalTeacherClient teachers = CreateTeachers(subject => subject == Subject.Calculus
            ? new AskOnDaysRule(1, 3)
            : new YesterdayAskedRule(Subject.Calculus));
        StudentHistory history = new();
        DaySimulator simulator = CreateSimulator(teachers, new FixedStrategy(AllSubjects(true)), history);

        for (int day = 1; day <= 4; day++)
        {
            await simulator.SimulateAsync(day, CancellationToken.None);
        }

        Assert.Equal([true, false, true, false], Enumerable.Range(1, 4).Select(d => history.WasAsked(d, Subject.Calculus)));
        Assert.Equal([false, true, false, true], Enumerable.Range(1, 4).Select(d => history.WasAsked(d, Subject.Physics)));
    }

    [Fact]
    public async Task Runner_AccumulatesPleasureAndResetsOnExpulsion()
    {
        // Студент прогуливает только физику; на третий день по ней спрашивают.
        bool[] decisions = AllSubjects(attend: true);
        decisions[(int)Subject.Physics] = false;
        LocalTeacherClient teachers = CreateTeachers(subject =>
            subject == Subject.Physics ? new AskOnDaysRule(3) : new AskOnDaysRule());
        SimulationRunner runner = new(CreateSimulator(teachers, new FixedStrategy(decisions), new StudentHistory()));

        Assert.Equal(2, (await runner.SimulateNextDayAsync(CancellationToken.None)).TotalPleasure);
        Assert.Equal(4, (await runner.SimulateNextDayAsync(CancellationToken.None)).TotalPleasure);

        SimulationProgress expelled = await runner.SimulateNextDayAsync(CancellationToken.None);

        Assert.True(expelled.Result.Expelled);
        Assert.Equal(0, expelled.TotalPleasure);
        Assert.True(runner.IsExpelled);
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.SimulateNextDayAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Session_FinishesAfterLastDayOfSemester()
    {
        SemesterSession session = CreateSession(CreateTeachers(_ => new AskOnDaysRule()), AllSubjects(true), semesterDays: 3);

        await session.SimulateNextDayAsync(CancellationToken.None);
        await session.SimulateNextDayAsync(CancellationToken.None);
        Assert.False(session.IsFinished);

        await session.SimulateNextDayAsync(CancellationToken.None);
        Assert.True(session.IsFinished);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SimulateNextDayAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Worker_StopsApplicationAfterExpulsion_AndProcessesNoMoreDays()
    {
        AskOnDaysRule english = new(3);
        LocalTeacherClient teachers = CreateTeachers(subject =>
            subject == Subject.English ? english : new AskOnDaysRule());
        SemesterSession session = CreateSession(teachers, AllSubjects(attend: false), semesterDays: 100);

        RecordingWriter writer = new();
        FakeLifetime lifetime = new();
        await RunWorkerAsync(session, writer, lifetime);

        Assert.Equal([1, 2, 3], writer.Days.Select(d => d.Day));
        Assert.True(writer.Days[^1].Result.Expelled);
        Assert.Null(writer.Finished);
        Assert.Equal(1, lifetime.StopCalls);
        Assert.Equal(3, english.Calls);
    }

    [Fact]
    public async Task Worker_StopsApplicationAtEndOfSemester()
    {
        SemesterSession session = CreateSession(CreateTeachers(_ => new AskOnDaysRule()), AllSubjects(attend: true), semesterDays: 4);

        RecordingWriter writer = new();
        FakeLifetime lifetime = new();
        await RunWorkerAsync(session, writer, lifetime);

        Assert.Equal([1, 2, 3, 4], writer.Days.Select(d => d.Day));
        Assert.Equal(4, writer.Finished?.Day);
        Assert.Equal(1, lifetime.StopCalls);
    }

    [Fact]
    public async Task Worker_WhenTeacherServiceIsUnavailable_ReportsAndStops()
    {
        StudentHistory history = new();
        DaySimulator simulator = new(
            Guid.NewGuid(),
            new FailingTeacherClient(),
            new FixedStrategy(AllSubjects(true)),
            history,
            DefaultOptions.GetSemesterParameters());
        SemesterSession session = new(Guid.NewGuid(), new SimulationRunner(simulator), semesterDays: 100);

        RecordingWriter writer = new();
        FakeLifetime lifetime = new();
        await RunWorkerAsync(session, writer, lifetime);

        Assert.Empty(writer.Days);
        Assert.Contains("Connection refused", writer.ServiceError);
        Assert.Equal(1, lifetime.StopCalls);
    }

    private static LocalTeacherClient CreateTeachers(Func<Subject, ITeacherRule> ruleFor)
    {
        return new LocalTeacherClient(Subjects.Select(subject => new Teacher(subject, ruleFor(subject))));
    }

    private static bool[] AllSubjects(bool attend)
    {
        return Enumerable.Repeat(attend, Subjects.Length).ToArray();
    }

    private static DaySimulator CreateSimulator(
        LocalTeacherClient teachers,
        ISkipStrategy strategy,
        StudentHistory history)
    {
        return new DaySimulator(Guid.NewGuid(), teachers, strategy, history, DefaultOptions.GetSemesterParameters());
    }

    private static SemesterSession CreateSession(LocalTeacherClient teachers, bool[] decisions, int semesterDays)
    {
        SimulationRunner runner = new(CreateSimulator(teachers, new FixedStrategy(decisions), new StudentHistory()));
        return new SemesterSession(Guid.NewGuid(), runner, semesterDays);
    }

    private static async Task RunWorkerAsync(SemesterSession session, RecordingWriter writer, FakeLifetime lifetime)
    {
        SimulationWorker worker = new(
            _ => Task.FromResult(session),
            writer,
            lifetime,
            Options.Create(new SimulationOptions { DayIntervalSeconds = 0.001 }));

        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
