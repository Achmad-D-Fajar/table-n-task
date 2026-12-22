using System.Text.Json;
using Microsoft.Data.Sqlite;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;

namespace TableNTaskWidget.Core.Data;

public sealed class PlannerRepository
{
    private readonly string _connectionString;

    public PlannerRepository(string databasePath)
    {
        var dir = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeSchema();
        EnsureSeeded();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    private void InitializeSchema()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS schedule_boards (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                active_preset_key TEXT NOT NULL,
                active_days_json TEXT NOT NULL,
                hide_unused_edge_slots INTEGER NOT NULL DEFAULT 0,
                sort_order INTEGER NOT NULL DEFAULT 0,
                created_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS board_time_slots (
                board_id TEXT NOT NULL,
                row_order INTEGER NOT NULL,
                slot_index INTEGER NULL,
                label TEXT NOT NULL,
                start_time TEXT NOT NULL,
                end_time TEXT NOT NULL,
                is_break INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (board_id, row_order),
                FOREIGN KEY (board_id) REFERENCES schedule_boards(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS schedule_entries (
                id TEXT PRIMARY KEY,
                board_id TEXT NOT NULL,
                day_of_week INTEGER NOT NULL,
                start_slot_index INTEGER NOT NULL,
                end_slot_index INTEGER NOT NULL,
                title TEXT NOT NULL,
                location TEXT NOT NULL DEFAULT '',
                subtitle TEXT NOT NULL DEFAULT '',
                category_key TEXT NOT NULL DEFAULT 'general',
                color_override TEXT NOT NULL DEFAULT '',
                FOREIGN KEY (board_id) REFERENCES schedule_boards(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS categories (
                key TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                color_hex TEXT NOT NULL,
                text_color_hex TEXT NOT NULL,
                sort_order INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS task_types (
                name TEXT PRIMARY KEY,
                color_hex TEXT NOT NULL,
                text_color_hex TEXT NOT NULL,
                sort_order INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS tasks (
                id TEXT PRIMARY KEY,
                title TEXT NOT NULL,
                task_type TEXT NOT NULL DEFAULT 'Task',
                category_key TEXT NULL,
                board_id TEXT NULL,
                schedule_entry_id TEXT NULL,
                due_date TEXT NULL,
                due_time TEXT NULL,
                priority INTEGER NOT NULL DEFAULT 1,
                status INTEGER NOT NULL DEFAULT 0,
                notes TEXT NOT NULL DEFAULT '',
                created_at_utc TEXT NOT NULL,
                completed_at_utc TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS custom_presets (
                key TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                short_label TEXT NOT NULL,
                description TEXT NOT NULL DEFAULT '',
                slots_json TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS scheduled_board_updates (
                id TEXT PRIMARY KEY,
                board_id TEXT NOT NULL,
                effective_date TEXT NOT NULL,
                label TEXT NOT NULL DEFAULT '',
                preset_key TEXT NOT NULL DEFAULT '',
                active_days_json TEXT NOT NULL,
                slots_json TEXT NOT NULL,
                replace_entries INTEGER NOT NULL DEFAULT 0,
                entries_json TEXT NOT NULL,
                is_applied INTEGER NOT NULL DEFAULT 0,
                applied_at_utc TEXT NULL,
                created_at_utc TEXT NOT NULL,
                FOREIGN KEY (board_id) REFERENCES schedule_boards(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS notified_events (
                event_key TEXT PRIMARY KEY,
                notified_at_utc TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_entries_board_day ON schedule_entries (board_id, day_of_week, start_slot_index);
            CREATE INDEX IF NOT EXISTS idx_tasks_status_due ON tasks (status, due_date);
            CREATE INDEX IF NOT EXISTS idx_sched_updates_pending ON scheduled_board_updates (is_applied, effective_date);
            """;
        cmd.ExecuteNonQuery();
    }

    public void EnsureSeeded()
    {
        if (GetCategories().Count == 0)
        {
            foreach (var cat in SchedulePresets.CreateDefaultCategories())
            {
                UpsertCategory(cat);
            }
        }

        if (GetTaskTypes().Count == 0)
        {
            foreach (var tt in SchedulePresets.CreateDefaultTaskTypes())
            {
                UpsertTaskType(tt);
            }
        }

        if (GetBoards().Count == 0)
        {
            var defaultBoard = new ScheduleBoard
            {
                Id = "main",
                Name = "Main Schedule",
                ActivePresetKey = SchedulePresets.UmRegulerKey,
                ActiveDays =
                [
                    DayOfWeek.Monday,
                    DayOfWeek.Tuesday,
                    DayOfWeek.Wednesday,
                    DayOfWeek.Thursday,
                    DayOfWeek.Friday
                ],
                HideUnusedEdgeSlots = false,
                SortOrder = 1,
                CreatedAtUtc = DateTime.UtcNow
            };
            UpsertBoard(defaultBoard);
            SaveBoardTimeSlots(defaultBoard.Id, SchedulePresets.CreateUmReguler().Slots);
        }
    }

    // ---- Boards ----

    public List<ScheduleBoard> GetBoards()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, active_preset_key, active_days_json, hide_unused_edge_slots, sort_order, created_at_utc FROM schedule_boards ORDER BY sort_order, created_at_utc;";
        using var reader = cmd.ExecuteReader();
        var list = new List<ScheduleBoard>();
        while (reader.Read())
        {
            var days = JsonSerializer.Deserialize<List<DayOfWeek>>(reader.GetString(3)) ?? [];
            list.Add(new ScheduleBoard
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                ActivePresetKey = reader.GetString(2),
                ActiveDays = days.Count > 0 ? days : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
                HideUnusedEdgeSlots = reader.GetInt32(4) == 1,
                SortOrder = reader.GetInt32(5),
                CreatedAtUtc = DateTime.TryParse(reader.GetString(6), out var dt) ? dt : DateTime.UtcNow
            });
        }
        return list;
    }

    public ScheduleBoard? GetBoard(string boardId) =>
        GetBoards().FirstOrDefault(b => string.Equals(b.Id, boardId, StringComparison.OrdinalIgnoreCase));

    public void UpsertBoard(ScheduleBoard board)
    {
        if (string.IsNullOrWhiteSpace(board.Id))
        {
            board.Id = Guid.NewGuid().ToString("N")[..10];
        }

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO schedule_boards (id, name, active_preset_key, active_days_json, hide_unused_edge_slots, sort_order, created_at_utc)
            VALUES ($id, $name, $preset, $days, $hide, $sort, $created)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                active_preset_key = excluded.active_preset_key,
                active_days_json = excluded.active_days_json,
                hide_unused_edge_slots = excluded.hide_unused_edge_slots,
                sort_order = excluded.sort_order;
            """;
        cmd.Parameters.AddWithValue("$id", board.Id);
        cmd.Parameters.AddWithValue("$name", board.Name.Trim());
        cmd.Parameters.AddWithValue("$preset", board.ActivePresetKey);
        cmd.Parameters.AddWithValue("$days", JsonSerializer.Serialize(board.ActiveDays));
        cmd.Parameters.AddWithValue("$hide", board.HideUnusedEdgeSlots ? 1 : 0);
        cmd.Parameters.AddWithValue("$sort", board.SortOrder);
        cmd.Parameters.AddWithValue("$created", board.CreatedAtUtc.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void DeleteBoard(string boardId)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var unlink = conn.CreateCommand())
        {
            unlink.Transaction = tx;
            unlink.CommandText = "UPDATE tasks SET board_id = NULL, schedule_entry_id = NULL WHERE board_id = $id;";
            unlink.Parameters.AddWithValue("$id", boardId);
            unlink.ExecuteNonQuery();
        }

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM schedule_boards WHERE id = $id;";
            del.Parameters.AddWithValue("$id", boardId);
            del.ExecuteNonQuery();
        }

        tx.Commit();
    }

    // ---- Time Slots & Presets ----

    public List<TimeSlotDefinition> GetBoardTimeSlots(string boardId)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT row_order, slot_index, label, start_time, end_time, is_break
            FROM board_time_slots
            WHERE board_id = $boardId
            ORDER BY row_order;
            """;
        cmd.Parameters.AddWithValue("$boardId", boardId);
        using var reader = cmd.ExecuteReader();
        var list = new List<TimeSlotDefinition>();
        while (reader.Read())
        {
            list.Add(new TimeSlotDefinition
            {
                RowOrder = reader.GetInt32(0),
                SlotIndex = reader.IsDBNull(1) ? null : reader.GetInt32(1),
                Label = reader.GetString(2),
                StartTime = TimeOnly.Parse(reader.GetString(3)),
                EndTime = TimeOnly.Parse(reader.GetString(4)),
                IsBreak = reader.GetInt32(5) == 1
            });
        }
        return list;
    }

    public void SaveBoardTimeSlots(string boardId, IEnumerable<TimeSlotDefinition> slots)
    {
        var normalized = SchedulePresets.NormalizeSlots(slots);
        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var clear = conn.CreateCommand())
        {
            clear.Transaction = tx;
            clear.CommandText = "DELETE FROM board_time_slots WHERE board_id = $boardId;";
            clear.Parameters.AddWithValue("$boardId", boardId);
            clear.ExecuteNonQuery();
        }

        foreach (var s in normalized)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO board_time_slots (board_id, row_order, slot_index, label, start_time, end_time, is_break)
                VALUES ($boardId, $row, $idx, $label, $start, $end, $isBreak);
                """;
            ins.Parameters.AddWithValue("$boardId", boardId);
            ins.Parameters.AddWithValue("$row", s.RowOrder);
            ins.Parameters.AddWithValue("$idx", (object?)s.SlotIndex ?? DBNull.Value);
            ins.Parameters.AddWithValue("$label", s.Label);
            ins.Parameters.AddWithValue("$start", s.StartTime.ToString("HH:mm"));
            ins.Parameters.AddWithValue("$end", s.EndTime.ToString("HH:mm"));
            ins.Parameters.AddWithValue("$isBreak", s.IsBreak ? 1 : 0);
            ins.ExecuteNonQuery();
        }

        // Preserve existing entries when changing presets/slots; clamp only if max slot index decreased.
        var maxSlot = normalized.Where(s => !s.IsBreak && s.SlotIndex.HasValue).Select(s => s.SlotIndex!.Value).DefaultIfEmpty(1).Max();
        using (var clampEnd = conn.CreateCommand())
        {
            clampEnd.Transaction = tx;
            clampEnd.CommandText = "UPDATE schedule_entries SET end_slot_index = $max WHERE board_id = $boardId AND end_slot_index > $max;";
            clampEnd.Parameters.AddWithValue("$max", maxSlot);
            clampEnd.Parameters.AddWithValue("$boardId", boardId);
            clampEnd.ExecuteNonQuery();
        }

        using (var clampStart = conn.CreateCommand())
        {
            clampStart.Transaction = tx;
            clampStart.CommandText = "UPDATE schedule_entries SET start_slot_index = $max WHERE board_id = $boardId AND start_slot_index > $max;";
            clampStart.Parameters.AddWithValue("$max", maxSlot);
            clampStart.Parameters.AddWithValue("$boardId", boardId);
            clampStart.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public bool ApplyPresetToBoard(string boardId, string presetKey)
    {
        var board = GetBoard(boardId);
        if (board is null) return false;

        var preset = GetAllPresets().FirstOrDefault(p => string.Equals(p.Key, presetKey, StringComparison.OrdinalIgnoreCase));
        if (preset is null) return false;

        board.ActivePresetKey = preset.Key;
        UpsertBoard(board);
        SaveBoardTimeSlots(boardId, preset.Slots);
        return true;
    }

    public List<SchedulePresetDefinition> GetCustomPresets()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT key, name, short_label, description, slots_json FROM custom_presets ORDER BY name;";
        using var reader = cmd.ExecuteReader();
        var list = new List<SchedulePresetDefinition>();
        while (reader.Read())
        {
            var slots = JsonSerializer.Deserialize<List<TimeSlotDefinition>>(reader.GetString(4)) ?? [];
            list.Add(new SchedulePresetDefinition
            {
                Key = reader.GetString(0),
                Name = reader.GetString(1),
                ShortLabel = reader.GetString(2),
                Description = reader.GetString(3),
                IsBuiltIn = false,
                Slots = SchedulePresets.NormalizeSlots(slots)
            });
        }
        return list;
    }

    public List<SchedulePresetDefinition> GetAllPresets() =>
        [.. SchedulePresets.BuiltInPresets, .. GetCustomPresets()];

    public void UpsertCustomPreset(SchedulePresetDefinition preset)
    {
        if (string.IsNullOrWhiteSpace(preset.Key))
        {
            preset.Key = $"custom-{Guid.NewGuid():N}"[..16];
        }

        var normalized = SchedulePresets.NormalizeSlots(preset.Slots);
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO custom_presets (key, name, short_label, description, slots_json)
            VALUES ($key, $name, $short, $desc, $slots)
            ON CONFLICT(key) DO UPDATE SET
                name = excluded.name,
                short_label = excluded.short_label,
                description = excluded.description,
                slots_json = excluded.slots_json;
            """;
        cmd.Parameters.AddWithValue("$key", preset.Key);
        cmd.Parameters.AddWithValue("$name", preset.Name.Trim());
        cmd.Parameters.AddWithValue("$short", string.IsNullOrWhiteSpace(preset.ShortLabel) ? "Custom" : preset.ShortLabel.Trim());
        cmd.Parameters.AddWithValue("$desc", preset.Description.Trim());
        cmd.Parameters.AddWithValue("$slots", JsonSerializer.Serialize(normalized));
        cmd.ExecuteNonQuery();
    }

    public void DeleteCustomPreset(string key)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM custom_presets WHERE key = $key;";
        cmd.Parameters.AddWithValue("$key", key);
        cmd.ExecuteNonQuery();
    }

    // ---- Schedule Entries ----

    public List<ScheduleEntry> GetEntriesForBoard(string boardId)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, board_id, day_of_week, start_slot_index, end_slot_index, title, location, subtitle, category_key, color_override
            FROM schedule_entries
            WHERE board_id = $boardId
            ORDER BY day_of_week, start_slot_index;
            """;
        cmd.Parameters.AddWithValue("$boardId", boardId);
        return ReadEntries(cmd);
    }

    public List<ScheduleEntry> GetAllEntries()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, board_id, day_of_week, start_slot_index, end_slot_index, title, location, subtitle, category_key, color_override
            FROM schedule_entries
            ORDER BY board_id, day_of_week, start_slot_index;
            """;
        return ReadEntries(cmd);
    }

    private static List<ScheduleEntry> ReadEntries(SqliteCommand cmd)
    {
        using var reader = cmd.ExecuteReader();
        var list = new List<ScheduleEntry>();
        while (reader.Read())
        {
            list.Add(new ScheduleEntry
            {
                Id = reader.GetString(0),
                BoardId = reader.GetString(1),
                DayOfWeek = (DayOfWeek)reader.GetInt32(2),
                StartSlotIndex = reader.GetInt32(3),
                EndSlotIndex = reader.GetInt32(4),
                Title = reader.GetString(5),
                Location = reader.GetString(6),
                Subtitle = reader.GetString(7),
                CategoryKey = reader.GetString(8),
                ColorOverride = reader.GetString(9)
            });
        }
        return list;
    }

    public void UpsertEntry(ScheduleEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Id))
        {
            entry.Id = Guid.NewGuid().ToString("N")[..12];
        }

        if (entry.EndSlotIndex < entry.StartSlotIndex)
        {
            (entry.StartSlotIndex, entry.EndSlotIndex) = (entry.EndSlotIndex, entry.StartSlotIndex);
        }

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO schedule_entries (id, board_id, day_of_week, start_slot_index, end_slot_index, title, location, subtitle, category_key, color_override)
            VALUES ($id, $boardId, $day, $start, $end, $title, $loc, $sub, $cat, $color)
            ON CONFLICT(id) DO UPDATE SET
                day_of_week = excluded.day_of_week,
                start_slot_index = excluded.start_slot_index,
                end_slot_index = excluded.end_slot_index,
                title = excluded.title,
                location = excluded.location,
                subtitle = excluded.subtitle,
                category_key = excluded.category_key,
                color_override = excluded.color_override;
            """;
        cmd.Parameters.AddWithValue("$id", entry.Id);
        cmd.Parameters.AddWithValue("$boardId", entry.BoardId);
        cmd.Parameters.AddWithValue("$day", (int)entry.DayOfWeek);
        cmd.Parameters.AddWithValue("$start", entry.StartSlotIndex);
        cmd.Parameters.AddWithValue("$end", entry.EndSlotIndex);
        cmd.Parameters.AddWithValue("$title", entry.Title.Trim());
        cmd.Parameters.AddWithValue("$loc", entry.Location.Trim());
        cmd.Parameters.AddWithValue("$sub", entry.Subtitle.Trim());
        cmd.Parameters.AddWithValue("$cat", string.IsNullOrWhiteSpace(entry.CategoryKey) ? "general" : entry.CategoryKey);
        cmd.Parameters.AddWithValue("$color", entry.ColorOverride.Trim());
        cmd.ExecuteNonQuery();
    }

    public List<ScheduleEntry> SaveMergedEntries(
        string boardId,
        IReadOnlyList<MergedSlotSpan> spans,
        ScheduleEntry template,
        bool replaceOverlaps = true)
    {
        var existing = GetEntriesForBoard(boardId);
        var created = new List<ScheduleEntry>();

        using var conn = Open();
        using var tx = conn.BeginTransaction();

        foreach (var span in spans)
        {
            if (replaceOverlaps)
            {
                var overlaps = SlotSelectionMerger.FindOverlaps(span, existing);
                foreach (var ov in overlaps)
                {
                    using var unlink = conn.CreateCommand();
                    unlink.Transaction = tx;
                    unlink.CommandText = "UPDATE tasks SET schedule_entry_id = NULL WHERE schedule_entry_id = $id;";
                    unlink.Parameters.AddWithValue("$id", ov.Id);
                    unlink.ExecuteNonQuery();

                    using var del = conn.CreateCommand();
                    del.Transaction = tx;
                    del.CommandText = "DELETE FROM schedule_entries WHERE id = $id;";
                    del.Parameters.AddWithValue("$id", ov.Id);
                    del.ExecuteNonQuery();

                    existing.Remove(ov);
                }
            }

            var entry = new ScheduleEntry
            {
                Id = Guid.NewGuid().ToString("N")[..12],
                BoardId = boardId,
                DayOfWeek = span.Day,
                StartSlotIndex = span.StartSlotIndex,
                EndSlotIndex = span.EndSlotIndex,
                Title = template.Title.Trim(),
                Location = template.Location.Trim(),
                Subtitle = template.Subtitle.Trim(),
                CategoryKey = string.IsNullOrWhiteSpace(template.CategoryKey) ? "general" : template.CategoryKey,
                ColorOverride = template.ColorOverride.Trim()
            };

            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO schedule_entries (id, board_id, day_of_week, start_slot_index, end_slot_index, title, location, subtitle, category_key, color_override)
                VALUES ($id, $boardId, $day, $start, $end, $title, $loc, $sub, $cat, $color);
                """;
            ins.Parameters.AddWithValue("$id", entry.Id);
            ins.Parameters.AddWithValue("$boardId", entry.BoardId);
            ins.Parameters.AddWithValue("$day", (int)entry.DayOfWeek);
            ins.Parameters.AddWithValue("$start", entry.StartSlotIndex);
            ins.Parameters.AddWithValue("$end", entry.EndSlotIndex);
            ins.Parameters.AddWithValue("$title", entry.Title);
            ins.Parameters.AddWithValue("$loc", entry.Location);
            ins.Parameters.AddWithValue("$sub", entry.Subtitle);
            ins.Parameters.AddWithValue("$cat", entry.CategoryKey);
            ins.Parameters.AddWithValue("$color", entry.ColorOverride);
            ins.ExecuteNonQuery();

            created.Add(entry);
            existing.Add(entry);
        }

        tx.Commit();
        return created;
    }

    public void DeleteEntry(string entryId)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var unlink = conn.CreateCommand())
        {
            unlink.Transaction = tx;
            unlink.CommandText = "UPDATE tasks SET schedule_entry_id = NULL WHERE schedule_entry_id = $id;";
            unlink.Parameters.AddWithValue("$id", entryId);
            unlink.ExecuteNonQuery();
        }

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM schedule_entries WHERE id = $id;";
            del.Parameters.AddWithValue("$id", entryId);
            del.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public void ReplaceAllEntriesForBoard(string boardId, IEnumerable<ScheduleEntry> newEntries)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var unlink = conn.CreateCommand())
        {
            unlink.Transaction = tx;
            unlink.CommandText = "UPDATE tasks SET schedule_entry_id = NULL WHERE board_id = $boardId;";
            unlink.Parameters.AddWithValue("$boardId", boardId);
            unlink.ExecuteNonQuery();
        }

        using (var clear = conn.CreateCommand())
        {
            clear.Transaction = tx;
            clear.CommandText = "DELETE FROM schedule_entries WHERE board_id = $boardId;";
            clear.Parameters.AddWithValue("$boardId", boardId);
            clear.ExecuteNonQuery();
        }

        foreach (var raw in newEntries)
        {
            var entry = raw.Clone();
            entry.BoardId = boardId;
            if (string.IsNullOrWhiteSpace(entry.Id))
            {
                entry.Id = Guid.NewGuid().ToString("N")[..12];
            }
            if (entry.EndSlotIndex < entry.StartSlotIndex)
            {
                (entry.StartSlotIndex, entry.EndSlotIndex) = (entry.EndSlotIndex, entry.StartSlotIndex);
            }

            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO schedule_entries (id, board_id, day_of_week, start_slot_index, end_slot_index, title, location, subtitle, category_key, color_override)
                VALUES ($id, $boardId, $day, $start, $end, $title, $loc, $sub, $cat, $color);
                """;
            ins.Parameters.AddWithValue("$id", entry.Id);
            ins.Parameters.AddWithValue("$boardId", entry.BoardId);
            ins.Parameters.AddWithValue("$day", (int)entry.DayOfWeek);
            ins.Parameters.AddWithValue("$start", entry.StartSlotIndex);
            ins.Parameters.AddWithValue("$end", entry.EndSlotIndex);
            ins.Parameters.AddWithValue("$title", entry.Title.Trim());
            ins.Parameters.AddWithValue("$loc", entry.Location.Trim());
            ins.Parameters.AddWithValue("$sub", entry.Subtitle.Trim());
            ins.Parameters.AddWithValue("$cat", string.IsNullOrWhiteSpace(entry.CategoryKey) ? "general" : entry.CategoryKey);
            ins.Parameters.AddWithValue("$color", entry.ColorOverride.Trim());
            ins.ExecuteNonQuery();
        }

        tx.Commit();
    }

    // ---- Scheduled Board Updates ----

    public List<ScheduledBoardUpdate> GetScheduledUpdates(string? boardId = null, bool includeApplied = false)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(boardId))
        {
            clauses.Add("board_id = $boardId");
            cmd.Parameters.AddWithValue("$boardId", boardId);
        }
        if (!includeApplied)
        {
            clauses.Add("is_applied = 0");
        }
        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : string.Empty;
        cmd.CommandText = $"""
            SELECT id, board_id, effective_date, label, preset_key, active_days_json, slots_json, replace_entries, entries_json, is_applied, applied_at_utc, created_at_utc
            FROM scheduled_board_updates
            {where}
            ORDER BY effective_date, created_at_utc;
            """;

        using var reader = cmd.ExecuteReader();
        var list = new List<ScheduledBoardUpdate>();
        while (reader.Read())
        {
            var days = JsonSerializer.Deserialize<List<DayOfWeek>>(reader.GetString(5)) ?? [];
            var slots = JsonSerializer.Deserialize<List<TimeSlotDefinition>>(reader.GetString(6)) ?? [];
            var entries = JsonSerializer.Deserialize<List<ScheduleEntry>>(reader.GetString(8)) ?? [];
            list.Add(new ScheduledBoardUpdate
            {
                Id = reader.GetString(0),
                BoardId = reader.GetString(1),
                EffectiveDate = DateOnly.Parse(reader.GetString(2)),
                Label = reader.GetString(3),
                PresetKey = reader.GetString(4),
                ActiveDays = days.Count > 0 ? days : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
                Slots = SchedulePresets.NormalizeSlots(slots),
                ReplaceEntries = reader.GetInt32(7) == 1,
                Entries = entries,
                IsApplied = reader.GetInt32(9) == 1,
                AppliedAtUtc = reader.IsDBNull(10) ? null : (DateTime.TryParse(reader.GetString(10), out var appDt) ? appDt : null),
                CreatedAtUtc = DateTime.TryParse(reader.GetString(11), out var crDt) ? crDt : DateTime.UtcNow
            });
        }
        return list;
    }

    public void UpsertScheduledUpdate(ScheduledBoardUpdate update)
    {
        if (string.IsNullOrWhiteSpace(update.Id))
        {
            update.Id = Guid.NewGuid().ToString("N")[..12];
        }

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO scheduled_board_updates (id, board_id, effective_date, label, preset_key, active_days_json, slots_json, replace_entries, entries_json, is_applied, applied_at_utc, created_at_utc)
            VALUES ($id, $boardId, $date, $label, $preset, $days, $slots, $replace, $entries, $applied, $appliedAt, $created)
            ON CONFLICT(id) DO UPDATE SET
                board_id = excluded.board_id,
                effective_date = excluded.effective_date,
                label = excluded.label,
                preset_key = excluded.preset_key,
                active_days_json = excluded.active_days_json,
                slots_json = excluded.slots_json,
                replace_entries = excluded.replace_entries,
                entries_json = excluded.entries_json,
                is_applied = excluded.is_applied,
                applied_at_utc = excluded.applied_at_utc;
            """;
        cmd.Parameters.AddWithValue("$id", update.Id);
        cmd.Parameters.AddWithValue("$boardId", update.BoardId);
        cmd.Parameters.AddWithValue("$date", update.EffectiveDate.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$label", update.Label.Trim());
        cmd.Parameters.AddWithValue("$preset", update.PresetKey);
        cmd.Parameters.AddWithValue("$days", JsonSerializer.Serialize(update.ActiveDays));
        cmd.Parameters.AddWithValue("$slots", JsonSerializer.Serialize(SchedulePresets.NormalizeSlots(update.Slots)));
        cmd.Parameters.AddWithValue("$replace", update.ReplaceEntries ? 1 : 0);
        cmd.Parameters.AddWithValue("$entries", JsonSerializer.Serialize(update.Entries));
        cmd.Parameters.AddWithValue("$applied", update.IsApplied ? 1 : 0);
        cmd.Parameters.AddWithValue("$appliedAt", update.AppliedAtUtc.HasValue ? update.AppliedAtUtc.Value.ToString("O") : DBNull.Value);
        cmd.Parameters.AddWithValue("$created", update.CreatedAtUtc.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void MarkScheduledUpdateApplied(string updateId, DateTime appliedAtUtc)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE scheduled_board_updates SET is_applied = 1, applied_at_utc = $at WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", updateId);
        cmd.Parameters.AddWithValue("$at", appliedAtUtc.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void DeleteScheduledUpdate(string updateId)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM scheduled_board_updates WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", updateId);
        cmd.ExecuteNonQuery();
    }

    // ---- Categories & Task Types ----

    public List<CategoryDefinition> GetCategories()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT key, name, color_hex, text_color_hex, sort_order FROM categories ORDER BY sort_order, name;";
        using var reader = cmd.ExecuteReader();
        var list = new List<CategoryDefinition>();
        while (reader.Read())
        {
            list.Add(new CategoryDefinition
            {
                Key = reader.GetString(0),
                Name = reader.GetString(1),
                ColorHex = reader.GetString(2),
                TextColorHex = reader.GetString(3),
                SortOrder = reader.GetInt32(4)
            });
        }
        return list;
    }

    public void UpsertCategory(CategoryDefinition category)
    {
        if (string.IsNullOrWhiteSpace(category.Key))
        {
            category.Key = Slugify(category.Name);
        }

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO categories (key, name, color_hex, text_color_hex, sort_order)
            VALUES ($key, $name, $color, $text, $sort)
            ON CONFLICT(key) DO UPDATE SET
                name = excluded.name,
                color_hex = excluded.color_hex,
                text_color_hex = excluded.text_color_hex,
                sort_order = excluded.sort_order;
            """;
        cmd.Parameters.AddWithValue("$key", category.Key);
        cmd.Parameters.AddWithValue("$name", category.Name.Trim());
        cmd.Parameters.AddWithValue("$color", category.ColorHex);
        cmd.Parameters.AddWithValue("$text", category.TextColorHex);
        cmd.Parameters.AddWithValue("$sort", category.SortOrder);
        cmd.ExecuteNonQuery();
    }

    public void DeleteCategory(string key)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var updTasks = conn.CreateCommand())
        {
            updTasks.Transaction = tx;
            updTasks.CommandText = "UPDATE tasks SET category_key = NULL WHERE category_key = $key;";
            updTasks.Parameters.AddWithValue("$key", key);
            updTasks.ExecuteNonQuery();
        }

        using (var updEntries = conn.CreateCommand())
        {
            updEntries.Transaction = tx;
            updEntries.CommandText = "UPDATE schedule_entries SET category_key = 'general' WHERE category_key = $key;";
            updEntries.Parameters.AddWithValue("$key", key);
            updEntries.ExecuteNonQuery();
        }

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM categories WHERE key = $key;";
            del.Parameters.AddWithValue("$key", key);
            del.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public List<TaskTypeDefinition> GetTaskTypes()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name, color_hex, text_color_hex, sort_order FROM task_types ORDER BY sort_order, name;";
        using var reader = cmd.ExecuteReader();
        var list = new List<TaskTypeDefinition>();
        while (reader.Read())
        {
            list.Add(new TaskTypeDefinition
            {
                Name = reader.GetString(0),
                ColorHex = reader.GetString(1),
                TextColorHex = reader.GetString(2),
                SortOrder = reader.GetInt32(3)
            });
        }
        return list;
    }

    public void UpsertTaskType(TaskTypeDefinition taskType)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO task_types (name, color_hex, text_color_hex, sort_order)
            VALUES ($name, $color, $text, $sort)
            ON CONFLICT(name) DO UPDATE SET
                color_hex = excluded.color_hex,
                text_color_hex = excluded.text_color_hex,
                sort_order = excluded.sort_order;
            """;
        cmd.Parameters.AddWithValue("$name", taskType.Name.Trim());
        cmd.Parameters.AddWithValue("$color", taskType.ColorHex);
        cmd.Parameters.AddWithValue("$text", taskType.TextColorHex);
        cmd.Parameters.AddWithValue("$sort", taskType.SortOrder);
        cmd.ExecuteNonQuery();
    }

    public void DeleteTaskType(string name)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM task_types WHERE name = $name;";
        cmd.Parameters.AddWithValue("$name", name);
        cmd.ExecuteNonQuery();
    }

    // ---- Tasks ----

    public List<TaskItem> GetAllTasks()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, title, task_type, category_key, board_id, schedule_entry_id, due_date, due_time, priority, status, notes, created_at_utc, completed_at_utc
            FROM tasks
            ORDER BY created_at_utc DESC;
            """;
        using var reader = cmd.ExecuteReader();
        var list = new List<TaskItem>();
        while (reader.Read())
        {
            list.Add(new TaskItem
            {
                Id = reader.GetString(0),
                Title = reader.GetString(1),
                TaskType = reader.GetString(2),
                CategoryKey = reader.IsDBNull(3) ? null : reader.GetString(3),
                BoardId = reader.IsDBNull(4) ? null : reader.GetString(4),
                ScheduleEntryId = reader.IsDBNull(5) ? null : reader.GetString(5),
                DueDate = reader.IsDBNull(6) ? null : DateOnly.Parse(reader.GetString(6)),
                DueTime = reader.IsDBNull(7) ? null : TimeOnly.Parse(reader.GetString(7)),
                Priority = (TaskPriority)reader.GetInt32(8),
                Status = (TaskItemStatus)reader.GetInt32(9),
                Notes = reader.GetString(10),
                CreatedAtUtc = DateTime.TryParse(reader.GetString(11), out var created) ? created : DateTime.UtcNow,
                CompletedAtUtc = reader.IsDBNull(12) ? null : (DateTime.TryParse(reader.GetString(12), out var completed) ? completed : null)
            });
        }
        return list;
    }

    public void UpsertTask(TaskItem task)
    {
        if (string.IsNullOrWhiteSpace(task.Id))
        {
            task.Id = Guid.NewGuid().ToString("N")[..12];
        }

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO tasks (id, title, task_type, category_key, board_id, schedule_entry_id, due_date, due_time, priority, status, notes, created_at_utc, completed_at_utc)
            VALUES ($id, $title, $type, $cat, $board, $entry, $dueDate, $dueTime, $priority, $status, $notes, $created, $completed)
            ON CONFLICT(id) DO UPDATE SET
                title = excluded.title,
                task_type = excluded.task_type,
                category_key = excluded.category_key,
                board_id = excluded.board_id,
                schedule_entry_id = excluded.schedule_entry_id,
                due_date = excluded.due_date,
                due_time = excluded.due_time,
                priority = excluded.priority,
                status = excluded.status,
                notes = excluded.notes,
                completed_at_utc = excluded.completed_at_utc;
            """;
        cmd.Parameters.AddWithValue("$id", task.Id);
        cmd.Parameters.AddWithValue("$title", task.Title.Trim());
        cmd.Parameters.AddWithValue("$type", string.IsNullOrWhiteSpace(task.TaskType) ? "Task" : task.TaskType.Trim());
        cmd.Parameters.AddWithValue("$cat", string.IsNullOrWhiteSpace(task.CategoryKey) ? DBNull.Value : task.CategoryKey);
        cmd.Parameters.AddWithValue("$board", string.IsNullOrWhiteSpace(task.BoardId) ? DBNull.Value : task.BoardId);
        cmd.Parameters.AddWithValue("$entry", string.IsNullOrWhiteSpace(task.ScheduleEntryId) ? DBNull.Value : task.ScheduleEntryId);
        cmd.Parameters.AddWithValue("$dueDate", task.DueDate.HasValue ? task.DueDate.Value.ToString("yyyy-MM-dd") : DBNull.Value);
        cmd.Parameters.AddWithValue("$dueTime", task.DueTime.HasValue ? task.DueTime.Value.ToString("HH:mm") : DBNull.Value);
        cmd.Parameters.AddWithValue("$priority", (int)task.Priority);
        cmd.Parameters.AddWithValue("$status", (int)task.Status);
        cmd.Parameters.AddWithValue("$notes", task.Notes.Trim());
        cmd.Parameters.AddWithValue("$created", task.CreatedAtUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$completed", task.CompletedAtUtc.HasValue ? task.CompletedAtUtc.Value.ToString("O") : DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public void SetTaskCompleted(string taskId, bool completed)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE tasks SET status = $status, completed_at_utc = $completedAt WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", taskId);
        cmd.Parameters.AddWithValue("$status", completed ? (int)TaskItemStatus.Completed : (int)TaskItemStatus.Pending);
        cmd.Parameters.AddWithValue("$completedAt", completed ? DateTime.UtcNow.ToString("O") : DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public void DeleteTask(string taskId)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM tasks WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", taskId);
        cmd.ExecuteNonQuery();
    }

    // ---- Notifications ----

    public bool HasNotified(string eventKey)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM notified_events WHERE event_key = $key LIMIT 1;";
        cmd.Parameters.AddWithValue("$key", eventKey);
        return cmd.ExecuteScalar() is not null;
    }

    public void MarkNotified(string eventKey)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO notified_events (event_key, notified_at_utc)
            VALUES ($key, $at);
            """;
        cmd.Parameters.AddWithValue("$key", eventKey);
        cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void PruneOldNotifications(int keepDays = 30)
    {
        var cutoff = DateTime.UtcNow.AddDays(-Math.Max(1, keepDays)).ToString("O");
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM notified_events WHERE notified_at_utc < $cutoff;";
        cmd.Parameters.AddWithValue("$cutoff", cutoff);
        cmd.ExecuteNonQuery();
    }

    // ---- Bulk Replace for Backup ----

    public void ClearAllData()
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        foreach (var table in new[] { "tasks", "scheduled_board_updates", "schedule_entries", "board_time_slots", "schedule_boards", "custom_presets", "task_types", "categories", "notified_events" })
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"DELETE FROM {table};";
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    private static string Slugify(string value)
    {
        var chars = value.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        var slug = new string(chars).Trim('-');
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return string.IsNullOrWhiteSpace(slug) ? Guid.NewGuid().ToString("N")[..8] : slug;
    }
}
