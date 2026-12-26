using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Nexus.Infrastructure.Persistence.Configurations;

internal static class EnumTextExtensions
{
    private const int MaxLength = 32;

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

        var names = string.Join(", ", Enum.GetNames<TEnum>().Select(name => $"'{name}'"));
        builder.ToTable(table => table.HasCheckConstraint($"ck_{builder.Metadata.GetTableName()}_{column}", $"{column} IN ({names})"));
    }
}
