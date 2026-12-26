using Nexus.Api.Contracts;
using Nexus.Application.Features.Auth;

namespace Nexus.UnitTests.Application;

public sealed class AuthModelsTests
{
    private const string Secret = "do-not-print-me";

    public static TheoryData<object> ModelsWithSecrets { get; } =
    [
        new RegisterRequest("Name", "name@nexus.example", Secret),
        new LoginRequest("name@nexus.example", Secret),
        new ChangePasswordRequest(Secret, Secret),
        new AuthSession(Secret, default, Secret, default, new CurrentUser(Guid.Empty, "", "", [], [])),
        new SessionResponse(Secret, default, new CurrentUser(Guid.Empty, "", "", [], [])),
    ];

    [Theory]
    [MemberData(nameof(ModelsWithSecrets), DisableDiscoveryEnumeration = true)]
    public void Secrets_do_not_appear_when_a_model_is_logged(object model) =>
        Assert.DoesNotContain(Secret, model.ToString(), StringComparison.Ordinal);
}
