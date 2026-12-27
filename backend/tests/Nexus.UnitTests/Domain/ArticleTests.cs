using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Domain.Exceptions;

namespace Nexus.UnitTests.Domain;

public sealed class ArticleTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    private static ArticleContent Content(ArticleState state = ArticleState.Draft) => new(" Title ", "Text", Guid.NewGuid(), null, state);

    /// <summary>Readers see since when an article is public, and a correction does not make it new.</summary>
    [Fact]
    public void The_date_of_publishing_stays_until_it_is_taken_offline()
    {
        var article = Article.Create(Guid.NewGuid(), Guid.NewGuid(), Content(), Now);
        Assert.Equal(("Title", null, 1), (article.Title, article.PublishedAt, article.Version));

        article.Change(Content(ArticleState.Published), Now.AddHours(1));
        article.Change(Content(ArticleState.Published), Now.AddHours(2));
        Assert.Equal(Now.AddHours(1), article.PublishedAt);

        article.Change(Content(), Now.AddHours(3));
        Assert.Null(article.PublishedAt);

        article.Change(Content(ArticleState.Published), Now.AddHours(4));
        Assert.Equal((Now.AddHours(4), 5), (article.PublishedAt, article.Version));
    }

    [Fact]
    public void Half_an_article_is_refused()
    {
        foreach (var (content, code) in new[]
        {
            (Content() with { Title = " " }, "article.invalid_title"),
            (Content() with { Title = new string('x', Article.TitleMaxLength + 1) }, "article.invalid_title"),
            (Content() with { Body = "" }, "article.invalid_body"),
            (Content() with { Body = new string('x', Article.BodyMaxLength + 1) }, "article.invalid_body"),
            (Content() with { DepartmentId = null, CategoryId = Guid.NewGuid() }, "article.category_without_department"),
        })
        {
            Assert.Equal(code, Assert.Throws<DomainException>(() => Article.Create(Guid.NewGuid(), Guid.NewGuid(), content, Now)).Code);
        }
    }
}
