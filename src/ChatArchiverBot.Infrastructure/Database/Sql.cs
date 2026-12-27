using Npgsql;
using NpgsqlTypes;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>Parameters with their database type stated, so that a missing value is still a typed one.</summary>
internal static class Sql
{
    public static NpgsqlParameter Text(string? value) => Of(value, NpgsqlDbType.Text);

    public static NpgsqlParameter Json(string? value) => Of(value, NpgsqlDbType.Jsonb);

    public static NpgsqlParameter Number(long? value) => Of(value, NpgsqlDbType.Bigint);

    public static NpgsqlParameter Integer(int value) => Of(value, NpgsqlDbType.Integer);

    public static NpgsqlParameter Flag(bool value) => Of(value, NpgsqlDbType.Boolean);

    public static NpgsqlParameter Numbers(long[] value) => Of(value, NpgsqlDbType.Array | NpgsqlDbType.Bigint);

    /// <summary>The database takes an instant only in UTC.</summary>
    public static NpgsqlParameter Instant(DateTimeOffset? value) => Of(value?.ToUniversalTime(), NpgsqlDbType.TimestampTz);

    public static NpgsqlParameter[] All(params NpgsqlParameter[] parameters) => parameters;

    private static NpgsqlParameter Of(object? value, NpgsqlDbType type) =>
        new() { Value = value ?? DBNull.Value, NpgsqlDbType = type };
}
