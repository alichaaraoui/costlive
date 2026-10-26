using CostLive.Contracts;
using Npgsql;
using NpgsqlTypes;

namespace CostLive.Api.Pricing;

/// <summary>Fast element writes that bypass EF change tracking: COPY for snapshots, batched upserts for deltas.</summary>
internal static class ElementWriter
{
    private const string Columns =
        "model_id, key, project_id, element_id, category, family_name, type_name, level, phase, is_demolished, " +
        "design_option, option_kind, area_sf, volume_cf, length_lf, count, params, updated_at";

    public static async Task ReplaceModelAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid projectId, Guid modelId,
        IReadOnlyList<ElementDto> elements, DateTimeOffset at, CancellationToken ct)
    {
        await using (var delete = new NpgsqlCommand("DELETE FROM elements WHERE model_id = @m", conn, tx))
        {
            delete.Parameters.AddWithValue("m", modelId);
            await delete.ExecuteNonQueryAsync(ct);
        }

        await using var writer = await conn.BeginBinaryImportAsync($"COPY elements ({Columns}) FROM STDIN (FORMAT BINARY)", ct);
        foreach (var e in elements)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(modelId, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(e.Key, NpgsqlDbType.Text, ct);
            await writer.WriteAsync(projectId, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(e.ElementId, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(e.Category, NpgsqlDbType.Text, ct);
            await writer.WriteAsync(e.FamilyName, NpgsqlDbType.Text, ct);
            await writer.WriteAsync(e.TypeName, NpgsqlDbType.Text, ct);
            await WriteNullableAsync(writer, e.Level, ct);
            await WriteNullableAsync(writer, e.Phase, ct);
            await writer.WriteAsync(e.IsDemolished, NpgsqlDbType.Boolean, ct);
            await WriteNullableAsync(writer, e.DesignOption, ct);
            await writer.WriteAsync(e.OptionKind.ToString(), NpgsqlDbType.Text, ct);
            await writer.WriteAsync(e.Q.AreaSf, NpgsqlDbType.Double, ct);
            await writer.WriteAsync(e.Q.VolumeCf, NpgsqlDbType.Double, ct);
            await writer.WriteAsync(e.Q.LengthLf, NpgsqlDbType.Double, ct);
            await writer.WriteAsync(e.Q.Count, NpgsqlDbType.Integer, ct);
            var json = ElementMapping.ParamsJson(e);
            if (json is null) await writer.WriteNullAsync(ct);
            else await writer.WriteAsync(json, NpgsqlDbType.Jsonb, ct);
            await writer.WriteAsync(at, NpgsqlDbType.TimestampTz, ct);
        }
        await writer.CompleteAsync(ct);
    }

    public static async Task ApplyDeltaAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid projectId, Guid modelId,
        IReadOnlyList<ElementDto> upserts, IReadOnlyList<string> removed, DateTimeOffset at, CancellationToken ct)
    {
        await using var batch = new NpgsqlBatch(conn, tx);

        if (removed.Count > 0)
        {
            var cmd = new NpgsqlBatchCommand("DELETE FROM elements WHERE model_id = @m AND key = ANY(@keys)");
            cmd.Parameters.AddWithValue("m", modelId);
            cmd.Parameters.AddWithValue("keys", removed.ToArray());
            batch.BatchCommands.Add(cmd);
        }

        foreach (var e in upserts)
        {
            var cmd = new NpgsqlBatchCommand(
                $"INSERT INTO elements ({Columns}) VALUES (@m, @k, @p, @eid, @cat, @fam, @type, @lvl, @ph, @demo, @opt, @kind, @a, @v, @l, @c, @params, @at) " +
                "ON CONFLICT (model_id, key) DO UPDATE SET element_id = EXCLUDED.element_id, category = EXCLUDED.category, " +
                "family_name = EXCLUDED.family_name, type_name = EXCLUDED.type_name, level = EXCLUDED.level, phase = EXCLUDED.phase, " +
                "is_demolished = EXCLUDED.is_demolished, design_option = EXCLUDED.design_option, option_kind = EXCLUDED.option_kind, " +
                "area_sf = EXCLUDED.area_sf, volume_cf = EXCLUDED.volume_cf, length_lf = EXCLUDED.length_lf, count = EXCLUDED.count, " +
                "params = EXCLUDED.params, updated_at = EXCLUDED.updated_at");
            var ps = cmd.Parameters;
            ps.AddWithValue("m", modelId);
            ps.AddWithValue("k", e.Key);
            ps.AddWithValue("p", projectId);
            ps.AddWithValue("eid", e.ElementId);
            ps.AddWithValue("cat", e.Category);
            ps.AddWithValue("fam", e.FamilyName);
            ps.AddWithValue("type", e.TypeName);
            ps.AddWithValue("lvl", (object?)e.Level ?? DBNull.Value);
            ps.AddWithValue("ph", (object?)e.Phase ?? DBNull.Value);
            ps.AddWithValue("demo", e.IsDemolished);
            ps.AddWithValue("opt", (object?)e.DesignOption ?? DBNull.Value);
            ps.AddWithValue("kind", e.OptionKind.ToString());
            ps.AddWithValue("a", e.Q.AreaSf);
            ps.AddWithValue("v", e.Q.VolumeCf);
            ps.AddWithValue("l", e.Q.LengthLf);
            ps.AddWithValue("c", e.Q.Count);
            ps.Add(new NpgsqlParameter("params", NpgsqlDbType.Jsonb) { Value = (object?)ElementMapping.ParamsJson(e) ?? DBNull.Value });
            ps.AddWithValue("at", at);
            batch.BatchCommands.Add(cmd);
        }

        if (batch.BatchCommands.Count > 0) await batch.ExecuteNonQueryAsync(ct);
    }

    private static Task WriteNullableAsync(NpgsqlBinaryImporter writer, string? value, CancellationToken ct) =>
        value is null ? writer.WriteNullAsync(ct) : writer.WriteAsync(value, NpgsqlDbType.Text, ct);
}
