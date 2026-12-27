using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Nexus.Infrastructure.Persistence.Configurations;

internal static class EnumTextExtensions
{
    private const int MaxLength = 32;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Stores an enum as its name, with a check constraint. The data stays readable, and reordering the
    /// members in code cannot change what existing rows mean.
    /// </summary>
    public static void HasEnumText<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> builder, Expression<Func<TEntity, TEnum>> property, string column)
        where TEntity : class
        where TEnum : struct, Enum
    {
        builder.Property(property).HasConversion<string>().HasMaxLength(MaxLength);
        builder.HasNamesOf<TEntity, TEnum>(column);
    }

    /// <summary>The same for a column that can be empty. A check constraint lets NULL pass.</summary>
    public static void HasOptionalEnumText<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> builder, Expression<Func<TEntity, TEnum?>> property, string column)
        where TEntity : class
        where TEnum : struct, Enum
    {
        builder.Property(property).HasConversion<string>().HasMaxLength(MaxLength);
        builder.HasNamesOf<TEntity, TEnum>(column);
    }

    /// <summary>
    /// Keeps a small value as jsonb. It is replaced as a whole and never edited in place, so comparing its
    /// text is enough to see a change.
    /// </summary>
    public static void HasJsonText<TValue, TStored>(this PropertyBuilder<TValue> property)
        where TStored : TValue =>
        property.HasColumnType("jsonb").HasConversion(
            value => JsonSerializer.Serialize(value, Json),
            text => JsonSerializer.Deserialize<TStored>(text, Json)!,
            new ValueComparer<TValue>(
                (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
                value => JsonSerializer.Serialize(value, Json).GetHashCode(StringComparison.Ordinal),
                value => value));

    private static void HasNamesOf<TEntity, TEnum>(this EntityTypeBuilder<TEntity> builder, string column)
        where TEntity : class
        where TEnum : struct, Enum
    {
        var names = string.Join(", ", Enum.GetNames<TEnum>().Select(name => $"'{name}'"));
        builder.ToTable(table => table.HasCheckConstraint($"ck_{builder.Metadata.GetTableName()}_{column}", $"{column} IN ({names})"));
    }
}
