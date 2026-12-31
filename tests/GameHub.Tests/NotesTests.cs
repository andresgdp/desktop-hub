using GameHub.Core;
using GameHub.Tests.Detection;

namespace GameHub.Tests;

public class NotesTests
{
    private static readonly DateOnly Today = new(2026, 12, 30);

    [Fact]
    public void Pending_tasks_move_on_to_today_and_done_ones_stay_on_their_day()
    {
        List<TaskItem> tasks = [];
        var old = DayTasks.Add(tasks, " Pagar la luz ", Today.AddDays(-3))!;
        var done = DayTasks.Add(tasks, "Llamar", Today.AddDays(-1))!;
        DayTasks.Tick(done, true, Today.AddDays(-1));
        var later = DayTasks.Add(tasks, "Viaje", Today.AddDays(1))!;

        Assert.Equal("Pagar la luz", old.Text);
        Assert.Equal([old], DayTasks.On(tasks, Today, Today));
        Assert.Equal([done], DayTasks.On(tasks, Today.AddDays(-1), Today));
        Assert.Equal([later], DayTasks.On(tasks, Today.AddDays(1), Today));
        Assert.Null(DayTasks.Add(tasks, "  ", Today));
    }

    [Fact]
    public void Ticking_puts_a_task_last_and_unticking_brings_it_back()
    {
        List<TaskItem> tasks = [];
        var a = DayTasks.Add(tasks, "a", Today)!;
        var b = DayTasks.Add(tasks, "b", Today)!;
        DayTasks.Tick(a, true, Today);
        Assert.Equal([b, a], DayTasks.On(tasks, Today, Today));
        DayTasks.Tick(a, false, Today);
        Assert.Equal([a, b], DayTasks.On(tasks, Today, Today));

        var later = DayTasks.Add(tasks, "c", Today.AddDays(2))!;
        DayTasks.Tick(later, true, Today);
        Assert.Equal([later], DayTasks.On(tasks, Today.AddDays(2), Today));
    }

    [Fact]
    public void A_daily_task_comes_back_every_day_and_remembers_when_it_was_done()
    {
        List<TaskItem> tasks = [];
        var water = DayTasks.Add(tasks, "Beber agua", Today.AddDays(-5), daily: true)!;
        DayTasks.Tick(water, true, Today, Today.AddDays(-1));
        Assert.False(DayTasks.IsDone(water, Today));
        Assert.Equal([water], DayTasks.On(tasks, Today, Today));
        Assert.Equal([water], DayTasks.On(tasks, Today.AddDays(40), Today));
        Assert.Equal([water], DayTasks.On(tasks, Today.AddDays(-1), Today));
        Assert.Empty(DayTasks.On(tasks, Today.AddDays(-2), Today)); // The past only shows what was done.
        DayTasks.Tick(water, true, Today, Today);
        Assert.True(DayTasks.IsDone(water, Today));
        Assert.False(DayTasks.IsDone(water, Today.AddDays(1)));

        DayTasks.Repeat(water, false, Today);
        Assert.Equal((Today, (DateOnly?)Today, false), (water.Day, water.Done, water.Daily));
        Assert.Empty(DayTasks.On(tasks, Today.AddDays(1), Today));
        DayTasks.Repeat(water, true, Today);
        Assert.True(DayTasks.IsDone(water, Today));
    }

    [Fact]
    public void Steps_skip_tasks_of_other_days()
    {
        List<TaskItem> tasks = [];
        var a = DayTasks.Add(tasks, "a", Today)!;
        DayTasks.Add(tasks, "otro día", Today.AddDays(1));
        var b = DayTasks.Add(tasks, "b", Today)!;
        DayTasks.Step(tasks, DayTasks.On(tasks, Today, Today), a, 1);
        Assert.Equal([b, a], DayTasks.On(tasks, Today, Today));
        DayTasks.Step(tasks, DayTasks.On(tasks, Today, Today), a, 1);
        Assert.Equal([b, a], DayTasks.On(tasks, Today, Today));
        DayTasks.Step(tasks, DayTasks.On(tasks, Today, Today), a, -1);
        Assert.Equal([a, b], DayTasks.On(tasks, Today, Today));
        Assert.Equal(3, tasks.Count);
    }

    [Fact]
    public void Notes_round_trip_and_keys_are_never_written_in_the_clear()
    {
        using var box = new Sandbox();
        var store = new HubStore(box.Root);
        var notes = store.LoadNotes();
        var board = notes.BoardFor("b");
        board.Ink = [1, 2, 3];
        board.Cards.Add(new BoardCard { Id = "k", Kind = CardKind.Key, Title = "Steam", Locked = Secret.Lock("ABCDE-ñ-12345") });
        DayTasks.Add(notes.TasksFor("t"), "Comprar", Today);
        store.SaveNotes(notes);

        Assert.DoesNotContain("ABCDE", File.ReadAllText(box.At("notes.json")));
        var loaded = store.LoadNotes();
        Assert.Equal("ABCDE-ñ-12345", Secret.Unlock(loaded.Boards["b"].Cards[0].Locked));
        Assert.Equal([1, 2, 3], loaded.Boards["b"].Ink!);
        Assert.Equal(Today, loaded.Tasks["t"][0].Day);
        loaded.Forget("b");
        Assert.Empty(loaded.Boards);
    }

    [Fact]
    public void A_key_from_elsewhere_does_not_break_anything()
    {
        Assert.Null(Secret.Unlock("AAAA"));
        Assert.Null(Secret.Unlock("no es base64"));
        Assert.Equal("", Secret.Unlock(Secret.Lock("")));
    }

    [Fact]
    public void Damaged_notes_are_kept_aside()
    {
        using var box = new Sandbox();
        box.File("notes.json", "{ roto");
        Assert.Empty(new HubStore(box.Root).LoadNotes().Boards);
        Assert.Single(Directory.GetFiles(box.Root, "notes.damaged-*"));
    }
}
