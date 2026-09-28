using System.ComponentModel.DataAnnotations;
using NotBook.Application.Auth;

namespace NotBook.Application.Validation
{
    // Surfaces PasswordPolicy as a normal model-validation error (a 400 with a
    // field-level message) instead of a service-layer exception after the fact.
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class PasswordAttribute : ValidationAttribute
    {
        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            var error = PasswordPolicy.Validate(value as string);
            return error == null
                ? ValidationResult.Success
                : new ValidationResult(error, [validationContext.MemberName ?? "Password"]);
        }
    }
}
