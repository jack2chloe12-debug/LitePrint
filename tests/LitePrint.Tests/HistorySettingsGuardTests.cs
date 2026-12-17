using System.Text.Json;
using LitePrint.Core;
using Xunit;

namespace LitePrint.Tests;

public class HistorySettingsGuardTests
{
    [Fact]
    public void History_UndoRedo_RestoresSnapshots()
    {
        var history = new History();
        var s0 = new DocumentState();
        var s1 = s0.Clone();
        s1.Top.Ticket = new TicketItem { DisplayName = "a.png", WidthMm = 50, HeightMm = 30, CenterXMm = 50, CenterYMm = 40 };
        history.Push(s0);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);

        var undone = history.Undo(s1);
        Assert.NotNull(undone);
        Assert.Null(undone!.Top.Ticket);
        Assert.True(history.CanRedo);
        Assert.False(history.CanUndo);

        var redone = history.Redo(undone);
        Assert.NotNull(redone);
        Assert.Equal("a.png", redone!.Top.Ticket!.DisplayName);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void History_Push_ClearsRedo_AndRespectsCapacity()
    {
        var history = new History { Capacity = 5 };
        for (int i = 0; i < 10; i++)
        {
            var s = new DocumentState();
            s.Top.Ticket = new TicketItem { WidthMm = 10 + i, HeightMm = 10, CenterXMm = 20, CenterYMm = 20 };
            history.Push(s);
        }
        Assert.Equal(5, history.UndoCount);
        var cur = new DocumentState();
        var last = history.Undo(cur);
        Assert.NotNull(last);
        Assert.Equal(19, last!.Top.Ticket!.WidthMm);
        Assert.True(history.CanRedo);
        history.Push(new DocumentState());
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void History_UndoRestores_AllEditKinds()
    {
        var history = new History();
        var original = new DocumentState();
        var t = new TicketItem
        {
            Kind = TicketKind.Image, DisplayName = "x.png", SourceId = "src-1", HasReliableSize = true,
            NaturalWidthMm = 100, NaturalHeightMm = 50, WidthMm = 100, HeightMm = 50, CenterXMm = 50, CenterYMm = 50
        };
        original.Top.Ticket = t;
        original.Top.Texts.Add(new TextItem { Text = "备注", XMm = 10, YMm = 10 });
        original.Bottom.Ticket = new TicketItem { DisplayName = "y.png", SourceId = "src-2", WidthMm = 30, HeightMm = 20, CenterXMm = 100, CenterYMm = 200 };

        var edited = original.Clone();
        edited.Top.Ticket!.SetRotation(37.5);
        edited.Top.Ticket!.ApplyCrop(0.1, 0.1, 0.8, 0.8);
        edited.Top.Ticket!.ScaleAround(new MmPoint(50, 50), 1.2);
        edited.Top.Ticket!.CenterXMm += 5;
        edited.Top.Texts[0].Text = "备注（已改）";
        edited.Top.Texts[0].FontSizePt = 18;
        // 互换
        (edited.Top, edited.Bottom) = (edited.Bottom, edited.Top);

        history.Push(original);
        var restored = history.Undo(edited)!;
        Assert.True(DocumentStateComparer.AreEquivalent(original, restored));
        Assert.Equal(0, restored.Top.Ticket!.RotationDegrees);
        Assert.False(restored.Top.Ticket!.IsCropped);
        Assert.Equal("备注", restored.Top.Texts[0].Text);
        Assert.Equal("y.png", restored.Bottom.Ticket!.DisplayName);
    }

    [Fact]
    public void Comparer_DetectsChanges_AndCloneIsEquivalent()
    {
        var state = new DocumentState();
        state.Top.Ticket = new TicketItem { WidthMm = 40, HeightMm = 20, CenterXMm = 30, CenterYMm = 30 };
        state.Top.Texts.Add(new TextItem { Text = "abc", XMm = 5, YMm = 5 });
        Assert.True(DocumentStateComparer.AreEquivalent(state, state.Clone()));

        var changed = state.Clone();
        changed.Top.Ticket!.RotationDegrees = 5;
        Assert.False(DocumentStateComparer.AreEquivalent(state, changed));

        changed = state.Clone();
        changed.Top.Texts[0].Text = "abd";
        Assert.False(DocumentStateComparer.AreEquivalent(state, changed));

        changed = state.Clone();
        changed.Layout.GapMm = 12;
        Assert.False(DocumentStateComparer.AreEquivalent(state, changed));
    }

    [Fact]
    public void History_CollectReferencedSourceIds_IncludesUndoStates()
    {
        var history = new History();
        var s0 = new DocumentState();
        s0.Top.Ticket = new TicketItem { SourceId = "src-1" };
        var s1 = new DocumentState();
        s1.Top.Ticket = new TicketItem { SourceId = "src-2" };
        history.Push(s0);
        var ids = history.CollectReferencedSourceIds(s1);
        Assert.Contains("src-1", ids);
        Assert.Contains("src-2", ids);
    }

    [Fact]
    public void Settings_RoundTrip_PersistsPreferencesOnly()
    {
        var dir = TestHelpers.NewTempDir();
        var path = Path.Combine(dir, "settings.json");
        var svc = new SettingsService(path);
        var s = new AppSettings
        {
            LastPrinter = "Microsoft Print to PDF",
            MarginLeftMm = 12, MarginRightMm = 10, MarginTopMm = 9, MarginBottomMm = 11, GapMm = 14,
            AutoTrim = false, ShowBorder = true, ShowCutLine = true, ShowOutputCheckPrompt = false,
            TextFontFamily = "楷体", TextFontSizePt = 16, TextColorHex = "#DC2626", TextBold = true, TextAlign = 2,
            WindowLeft = 100, WindowTop = 50, WindowWidth = 1400, WindowHeight = 900, WindowMaximized = false,
            FirstRunCompleted = true
        };
        svc.Save(s);
        var loaded = svc.Load();
        Assert.Equal("Microsoft Print to PDF", loaded.LastPrinter);
        Assert.Equal(12, loaded.MarginLeftMm);
        Assert.Equal(14, loaded.GapMm);
        Assert.False(loaded.AutoTrim);
        Assert.True(loaded.ShowBorder);
        Assert.True(loaded.ShowCutLine);
        Assert.False(loaded.ShowOutputCheckPrompt);
        Assert.Equal("楷体", loaded.TextFontFamily);
        Assert.Equal(16, loaded.TextFontSizePt);
        Assert.Equal("#DC2626", loaded.TextColorHex);
        Assert.True(loaded.TextBold);
        Assert.Equal(2, loaded.TextAlign);
        Assert.Equal(1400, loaded.WindowWidth);
        Assert.True(loaded.FirstRunCompleted);

        var json = File.ReadAllText(path);
        Assert.DoesNotContain("SourceId", json);
        Assert.DoesNotContain("Ticket", json);
        Assert.DoesNotContain("备注", json);
        Assert.DoesNotContain("Note", json);
    }

    [Fact]
    public void Settings_AppliesToLayout_AndCapturesBack()
    {
        var s = new AppSettings { MarginLeftMm = 20, MarginRightMm = 20, GapMm = 30, AutoTrim = false, ShowBorder = true, ShowCutLine = true };
        var layout = new PaperLayout();
        s.ApplyToLayout(layout);
        Assert.Equal(20, layout.MarginLeftMm);
        Assert.Equal(30, layout.GapMm);
        Assert.False(layout.AutoTrim);
        Assert.True(layout.ShowBorder);
        Assert.True(layout.ShowCutLine);
        var s2 = new AppSettings();
        s2.CaptureFromLayout(layout);
        Assert.Equal(20, s2.MarginLeftMm);
        Assert.Equal(30, s2.GapMm);
        Assert.True(s2.ShowBorder);
    }

    [Fact]
    public void Settings_CorruptFile_FallsBackToDefaults()
    {
        var dir = TestHelpers.NewTempDir();
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, "{ not valid json !!");
        var loaded = new SettingsService(path).Load();
        Assert.Equal(8, loaded.MarginLeftMm);
        Assert.Equal(8, loaded.GapMm);
        Assert.True(loaded.AutoTrim);
        Assert.True(loaded.ShowOutputCheckPrompt);
        Assert.Null(loaded.LastPrinter);
    }

    [Fact]
    public void Settings_Sanitize_ClampsInvalidValues()
    {
        var s = new AppSettings
        {
            MarginLeftMm = 999, MarginRightMm = -5, GapMm = 500,
            TextFontSizePt = 1000, TextColorHex = "red; drop table", TextAlign = 99,
            LayoutMode = "weird", PaperOrientation = "Landscape",
            WindowWidth = double.NaN, WindowHeight = -10
        };
        SettingsService.Sanitize(s);
        Assert.Equal(PaperLayout.MaxMarginMm, s.MarginLeftMm);
        Assert.Equal(PaperLayout.MinMarginMm, s.MarginRightMm);
        Assert.Equal(PaperLayout.MaxGapMm, s.GapMm);
        Assert.InRange(s.TextFontSizePt, 6, 96);
        Assert.True(SettingsService.IsHexColor(s.TextColorHex));
        Assert.InRange(s.TextAlign, 0, 2);
        Assert.Equal("A4-Portrait-Dual", s.LayoutMode);
        Assert.Equal("Portrait", s.PaperOrientation);
        Assert.Null(s.WindowWidth);
        Assert.Null(s.WindowHeight);
    }

    [Fact]
    public void Settings_DefaultPath_IsUnderLocalAppDataLitePrint()
    {
        var svc = new SettingsService();
        Assert.EndsWith(Path.Combine("LitePrint", "settings.json"), svc.FilePath);
        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), svc.FilePath);
    }

    [Fact]
    public void SubmissionGuard_PreventsConcurrentAndRapidResubmission()
    {
        var guard = new SubmissionGuard();
        Assert.True(guard.TryBegin());
        Assert.True(guard.IsBusy);
        Assert.False(guard.TryBegin());
        guard.End();
        Assert.False(guard.IsBusy);
        Assert.False(guard.TryBegin()); // 冷却期内拒绝
        Thread.Sleep(guard.CooldownMs + 150);
        Assert.True(guard.TryBegin());
        guard.Abort();
        Assert.False(guard.IsBusy);
        Assert.True(guard.TryBegin()); // 中止不进入冷却
        guard.End();
    }

    [Fact]
    public void SubmissionGuard_ParallelAttempts_OnlyOneWins()
    {
        var guard = new SubmissionGuard();
        int wins = 0;
        Parallel.For(0, 32, _ =>
        {
            if (guard.TryBegin())
            {
                Interlocked.Increment(ref wins);
            }
        });
        Assert.Equal(1, wins);
        guard.Abort();
    }
}