namespace Nexus.Application.Common;

/// <summary>PostgreSQL functions for use inside queries. They have no meaning outside of one.</summary>
public static class SqlFunctions
{
    /// <summary>
    /// The position, from 1, of the last of these ascending instants that is not later than the value.
    /// Groups by periods of any length, so the hours and days of a report are decided in one place: here,
    /// not once more in the database.
    /// </summary>
    public static int WidthBucket(DateTimeOffset value, DateTimeOffset[] starts) =>
        throw new InvalidOperationException("Only for use in a database query.");
}
