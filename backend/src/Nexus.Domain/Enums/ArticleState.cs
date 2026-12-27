namespace Nexus.Domain.Enums;

public enum ArticleState
{
    /// <summary>Known only to those who may change it.</summary>
    Draft,

    /// <summary>Can be read by everybody in the organisation.</summary>
    Published,
}
