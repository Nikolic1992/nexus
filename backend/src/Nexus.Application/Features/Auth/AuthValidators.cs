using FluentValidation;
using Nexus.Application.Identity;

namespace Nexus.Application.Features.Auth;

internal sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(r => r.DisplayName).DisplayName();
        RuleFor(r => r.Email).Email();
        RuleFor(r => r.Password).NewPassword();
    }
}

internal sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.Email).Email();

        // Only the upper limit: an account created under an older, shorter policy must still open.
        RuleFor(r => r.Password).ExistingPassword();
    }
}

internal sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(r => r.CurrentPassword).ExistingPassword();
        RuleFor(r => r.NewPassword)
            .NewPassword()
            .NotEqual(r => r.CurrentPassword).WithMessage("Choose a password that differs from the current one.");
    }
}

internal sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator() => RuleFor(r => r.DisplayName).DisplayName();
}

internal static class AuthRules
{
    public static IRuleBuilderOptions<T, string> DisplayName<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .NotEmpty().WithMessage("Enter your name.")
        .MaximumLength(ApplicationUser.DisplayNameMaxLength)
        .WithMessage($"Use {ApplicationUser.DisplayNameMaxLength} characters or fewer.")
        .Must(name => !name.Any(char.IsControl)).WithMessage("Remove line breaks and other control characters.");

    public static IRuleBuilderOptions<T, string> Email<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .NotEmpty().WithMessage("Enter your email address.")
        .MaximumLength(ApplicationUser.EmailMaxLength)
        .WithMessage($"Use {ApplicationUser.EmailMaxLength} characters or fewer.")
        .EmailAddress().WithMessage("Enter an email address such as name@company.com.")
        .Must(email => !email.Trim().Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        .WithMessage("Enter an email address such as name@company.com.");

    public static IRuleBuilderOptions<T, string> ExistingPassword<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .NotEmpty().WithMessage("Enter your password.")
        .MaximumLength(PasswordPolicy.MaxLength).WithMessage($"Use {PasswordPolicy.MaxLength} characters or fewer.");

    public static IRuleBuilderOptions<T, string> NewPassword<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .NotEmpty().WithMessage("Choose a password.")
        .MinimumLength(PasswordPolicy.MinLength).WithMessage($"Use at least {PasswordPolicy.MinLength} characters.")
        .MaximumLength(PasswordPolicy.MaxLength).WithMessage($"Use {PasswordPolicy.MaxLength} characters or fewer.");
}
