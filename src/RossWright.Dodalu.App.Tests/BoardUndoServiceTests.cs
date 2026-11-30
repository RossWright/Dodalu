using System.Text.Json;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class BoardUndoServiceTests
{
    [Fact]
    public void Undo_restores_prior_snapshot_and_enables_redo()
    {
        var undo = new BoardUndoService();
        const string root = @"C:\proj";
        var before = CreateBoard("to-do", title: "before");
        var after = CreateBoard("doing", title: "after");

        undo.RecordLocal(root, before);
        Assert.True(undo.CanUndo(root));
        Assert.False(undo.CanRedo(root));

        Assert.True(undo.TryUndo(root, after, out var restored));
        Assert.Equal("to-do", restored.Cards[0].StageId);
        Assert.Equal("before", restored.Cards[0].Title);
        Assert.False(undo.CanUndo(root));
        Assert.True(undo.CanRedo(root));

        Assert.True(undo.TryRedo(root, restored, out var redone));
        Assert.Equal("doing", redone.Cards[0].StageId);
        Assert.Equal("after", redone.Cards[0].Title);
        Assert.True(undo.CanUndo(root));
        Assert.False(undo.CanRedo(root));
    }

    [Fact]
    public void Look_only_undo_restores_appearance_and_keeps_content()
    {
        var undo = new BoardUndoService();
        const string root = @"C:\proj-look";
        var before = CreateBoard("to-do", "card");
        before.Appearance.BackgroundColor = "#111111";
        before.Appearance.CardBackgroundColor = "#222222";

        var after = CreateBoard("to-do", "card");
        after.Appearance.BackgroundColor = "#abcdef";
        after.Appearance.CardBackgroundColor = "#fedcba";

        undo.RecordLookLocal(root, before);
        Assert.True(undo.TryUndo(root, after, out var restored));
        Assert.Equal("card", restored.Cards[0].Title);
        Assert.Equal("#111111", restored.Appearance.BackgroundColor);
        Assert.Equal("#222222", restored.Appearance.CardBackgroundColor);
        Assert.True(undo.CanRedo(root));

        Assert.True(undo.TryRedo(root, restored, out var redone));
        Assert.Equal("#abcdef", redone.Appearance.BackgroundColor);
        Assert.Equal("#fedcba", redone.Appearance.CardBackgroundColor);
    }

    [Fact]
    public void New_action_clears_redo()
    {
        var undo = new BoardUndoService();
        const string root = @"C:\proj";
        undo.RecordLocal(root, CreateBoard("to-do", "a"));
        undo.TryUndo(root, CreateBoard("doing", "b"), out _);
        Assert.True(undo.CanRedo(root));

        undo.RecordLocal(root, CreateBoard("to-do", "c"));
        Assert.False(undo.CanRedo(root));
        Assert.True(undo.CanUndo(root));
    }

    [Fact]
    public void Caps_undo_depth_at_100()
    {
        var undo = new BoardUndoService();
        const string root = @"C:\proj";
        for (var i = 0; i < BoardUndoService.MaxDepth + 25; i++)
        {
            undo.RecordLocal(root, CreateBoard("to-do", $"card-{i}"));
        }

        var count = 0;
        var current = CreateBoard("to-do", "current");
        while (undo.TryUndo(root, current, out var restored))
        {
            count++;
            current = restored;
        }

        Assert.Equal(BoardUndoService.MaxDepth, count);
    }

    [Fact]
    public void External_entry_preserves_origin_for_warning()
    {
        var undo = new BoardUndoService();
        const string root = @"C:\proj";
        undo.RecordLocal(root, CreateBoard("to-do", "local-before"));
        undo.RecordExternal(root, CreateBoard("doing", "before-external"), TimeSpan.Zero);

        Assert.True(undo.TryPeekUndoOrigin(root, out var origin));
        Assert.Equal(BoardUndoOrigin.External, origin);

        Assert.True(undo.TryUndo(root, CreateBoard("to-do", "after-external"), out var restored));
        Assert.Equal("before-external", restored.Cards[0].Title);
        Assert.Equal("doing", restored.Cards[0].StageId);

        Assert.True(undo.TryPeekRedoOrigin(root, out var redoOrigin));
        Assert.Equal(BoardUndoOrigin.External, redoOrigin);
    }

    [Fact]
    public void External_reloads_within_coalesce_window_share_one_undo_entry()
    {
        var undo = new BoardUndoService();
        const string root = @"C:\proj";
        var window = TimeSpan.FromSeconds(5);

        undo.RecordExternal(root, CreateBoard("to-do", "before-burst"), window);
        undo.RecordExternal(root, CreateBoard("doing", "mid-burst"), window);
        undo.RecordExternal(root, CreateBoard("doing", "late-burst"), window);

        Assert.Equal(1, undo.GetUndoCount(root));

        Assert.True(undo.TryUndo(root, CreateBoard("done", "after-burst"), out var restored));
        Assert.Equal("before-burst", restored.Cards[0].Title);
        Assert.Equal("to-do", restored.Cards[0].StageId);
        Assert.False(undo.CanUndo(root));
    }

    [Fact]
    public void External_reloads_outside_coalesce_window_stay_separate()
    {
        var undo = new BoardUndoService();
        const string root = @"C:\proj";

        undo.RecordExternal(root, CreateBoard("to-do", "first"), TimeSpan.Zero);
        undo.RecordExternal(root, CreateBoard("doing", "second"), TimeSpan.Zero);

        Assert.Equal(2, undo.GetUndoCount(root));
    }

    [Fact]
    public void Staged_backing_file_is_attached_to_next_local_record_and_returned_on_undo()
    {
        var undo = new BoardUndoService();
        var root = Path.Combine(Path.GetTempPath(), "dodalu-undo-spec", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var relative = "docs/dodalu/cards/sample.md";
            var absolute = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            var bytes = "# Hello spec\n"u8.ToArray();
            File.WriteAllBytes(absolute, bytes);

            var before = CreateBoard("to-do", "with-spec", relative);
            var after = CreateBoard("to-do", "with-spec", backingDoc: null);

            undo.StageBackingFileForNextRecord(root, new BackingFileSnapshot(relative, bytes));
            File.Delete(absolute);
            undo.RecordLocal(root, before);

            Assert.Single(undo.PeekUndoRestorableFiles(root));
            Assert.Equal(relative, undo.PeekUndoRestorableFiles(root)[0].RelativePath);

            Assert.True(undo.TryUndo(root, after, out var restored, out var files));
            Assert.Equal(relative, restored.Cards[0].BackingDoc);
            Assert.Single(files);
            Assert.Equal(bytes, files[0].Utf8Bytes);

            BackingFileSnapshots.RestoreAll(root, files);
            Assert.True(File.Exists(absolute));
            Assert.Equal(bytes, File.ReadAllBytes(absolute));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void Undo_then_redo_then_undo_recaptures_file_from_disk()
    {
        var undo = new BoardUndoService();
        var root = Path.Combine(Path.GetTempPath(), "dodalu-undo-spec", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var relative = "docs/card.md";
            var absolute = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            var bytes = "# Spec\n"u8.ToArray();

            var withSpec = CreateBoard("to-do", "card", relative);
            var withoutSpec = CreateBoard("to-do", "card", backingDoc: null);

            undo.StageBackingFileForNextRecord(root, new BackingFileSnapshot(relative, bytes));
            undo.RecordLocal(root, withSpec);

            Assert.True(undo.TryUndo(root, withoutSpec, out var restored, out var restore1));
            BackingFileSnapshots.RestoreAll(root, restore1);
            Assert.True(File.Exists(absolute));

            Assert.True(undo.TryRedo(root, restored, out var redone, out _));
            // Redo clears the link; leave the orphan file on disk (same as dissociate).
            Assert.True(string.IsNullOrWhiteSpace(redone.Cards[0].BackingDoc));

            // Captured onto undo when redoing — second undo can restore again even if deleted.
            File.Delete(absolute);
            Assert.True(undo.TryUndo(root, redone, out _, out var restore2));
            Assert.Single(restore2);
            BackingFileSnapshots.RestoreAll(root, restore2);
            Assert.True(File.Exists(absolute));
            Assert.Equal(bytes, File.ReadAllBytes(absolute));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void One_window_history_undoes_the_latest_project_first()
    {
        var undo = new BoardUndoService();
        var boardA = Path.Combine(Path.GetTempPath(), "dodalu-undo-a-" + Guid.NewGuid().ToString("N"));
        var boardB = Path.Combine(Path.GetTempPath(), "dodalu-undo-b-" + Guid.NewGuid().ToString("N"));
        undo.RecordLocal(boardA, CreateBoard("to-do", "a-before"));
        undo.RecordLocal(boardB, CreateBoard("doing", "b-before"));

        Assert.Equal(2, undo.GetUndoCount());
        Assert.True(undo.TryUndo(boardA, CreateBoard("done", "b-after"), out var restored));
        Assert.Equal("b-before", restored.Cards[0].Title);
        Assert.Equal("doing", restored.Cards[0].StageId);

        Assert.True(undo.TryPeek(out var peek));
        Assert.Equal(Normalize(boardA), peek.ProjectRoot, ignoreCase: true);
    }

    [Fact]
    public void Gesture_coalesce_keeps_the_earliest_before_and_attaches_new_surfaces()
    {
        var undo = new BoardUndoService();
        var root = Path.Combine(Path.GetTempPath(), "dodalu-undo-gesture-" + Guid.NewGuid().ToString("N"));
        var window = TimeSpan.FromSeconds(2);
        var first = CreateBoard("to-do", "card");
        first.Appearance.BackgroundColor = "#111111";
        var later = CreateBoard("to-do", "card");
        later.Appearance.BackgroundColor = "#222222";
        var after = CreateBoard("to-do", "card");
        after.Appearance.BackgroundColor = "#333333";
        var workBefore = JsonSerializer.SerializeToUtf8Bytes(
            DodaluWorkFile.CreateEmpty(),
            DodaluJsonOptions.Create(indented: false));

        undo.Record(
            new UndoSurfaces { ProjectRoot = root, LookJson = undo.SerializeLook(first) },
            coalesceKey: "look:appearance",
            coalesceWindow: window);
        undo.Record(
            new UndoSurfaces
            {
                ProjectRoot = root,
                LookJson = undo.SerializeLook(later),
                WorkJson = workBefore
            },
            coalesceKey: "look:appearance",
            coalesceWindow: window);

        Assert.Equal(1, undo.GetUndoCount());
        Assert.True(undo.TryGetTop(redo: false, out var top));
        Assert.Equal(undo.SerializeLook(first), top.LookJson);
        Assert.Equal(workBefore, top.WorkJson);

        Assert.True(undo.TryUndo(root, after, out var restored));
        Assert.Equal("#111111", restored.Appearance.BackgroundColor);
        Assert.Equal("card", restored.Cards[0].Title);
    }

    [Fact]
    public void Different_coalesce_keys_stay_separate()
    {
        var undo = new BoardUndoService();
        var root = Path.Combine(Path.GetTempPath(), "dodalu-undo-keys-" + Guid.NewGuid().ToString("N"));
        var window = TimeSpan.FromSeconds(2);
        undo.Record(
            new UndoSurfaces { ProjectRoot = root, LookJson = undo.SerializeLook(CreateBoard("to-do", "card")) },
            coalesceKey: "look:appearance",
            coalesceWindow: window);
        undo.Record(
            new UndoSurfaces { AppChromeJson = [1, 2, 3] },
            coalesceKey: "app:zoom",
            coalesceWindow: window);

        Assert.Equal(2, undo.GetUndoCount());
    }

    [Fact]
    public void Work_round_trip_does_not_require_content()
    {
        var undo = new BoardUndoService();
        var root = Path.Combine(Path.GetTempPath(), "dodalu-undo-work-" + Guid.NewGuid().ToString("N"));
        var before = JsonSerializer.SerializeToUtf8Bytes(
            DodaluWorkFile.CreateEmpty(),
            DodaluJsonOptions.Create(indented: false));
        var changed = DodaluWorkFile.CreateEmpty();
        changed.Cards["00001"] = new CardWorkLog();
        var after = JsonSerializer.SerializeToUtf8Bytes(changed, DodaluJsonOptions.Create(indented: false));

        undo.Record(new UndoSurfaces { ProjectRoot = root, WorkJson = before });
        Assert.True(undo.TryUndo(
            new UndoSurfaces { ProjectRoot = root, WorkJson = after },
            out var restored));
        Assert.Equal(before, restored.WorkJson);
        Assert.False(restored.HasContent);
        Assert.False(restored.HasLook);
    }

    [Fact]
    public void External_snapshot_includes_content_and_look()
    {
        var undo = new BoardUndoService();
        var root = Path.Combine(Path.GetTempPath(), "dodalu-undo-ext-" + Guid.NewGuid().ToString("N"));
        var before = CreateBoard("to-do", "before");
        before.Appearance.BackgroundColor = "#111111";
        undo.RecordExternal(root, before, TimeSpan.Zero);

        Assert.True(undo.TryGetTop(redo: false, out var top));
        Assert.True(top.HasContent);
        Assert.True(top.HasLook);
        Assert.Equal(BoardUndoOrigin.External, undo.TryPeek(out var peek) ? peek.Origin : BoardUndoOrigin.Local);
    }

    private static string Normalize(string projectRoot) =>
        Path.GetFullPath(projectRoot.Trim())
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static DodaluState CreateBoard(string stage, string title, string? backingDoc = null)
    {
        return new DodaluState
        {
            Stages =
            [
                new StageDefinition { Id = "to-do", Title = "To Do", Index = 10 },
                new StageDefinition { Id = "doing", Title = "Doing", Index = 20 }
            ],
            Cards =
            [
                new CardRecord
                {
                    Id = "00001",
                    Title = title,
                    Stage = stage,
                    Index = 10,
                    BackingDoc = backingDoc ?? ""
                }
            ]
        };
    }
}
