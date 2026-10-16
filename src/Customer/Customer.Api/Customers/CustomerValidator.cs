using System.Text.RegularExpressions;

namespace YgzBank.Customer.Api.Customers;

// -----------------------------------------------------------------------------
// Müşteri kayıt isteğinin doğrulanması. Kurallar ve allowlist yaklaşımı
// Onboarding'deki ApplicationValidator ile aynı; açıklamaları orada.
// -----------------------------------------------------------------------------
public static partial class CustomerValidator
{
    public static Dictionary<string, string[]> Validate(CreateCustomerRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (!IsValidName(request.FirstName))
        {
            errors["firstName"] = ["Ad 2-50 karakter olmalı ve yalnız harf içermelidir."];
        }

        if (!IsValidName(request.LastName))
        {
            errors["lastName"] = ["Soyad 2-50 karakter olmalı ve yalnız harf içermelidir."];
        }

        if (!NationalIdValidator.IsValid(request.NationalId?.Trim()))
        {
            errors["nationalId"] = ["Geçerli bir T.C. Kimlik Numarası girin."];
        }

        return errors;
    }

    private static bool IsValidName(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: >= 2 and <= 50 } && NameRegex().IsMatch(trimmed);
    }

    [GeneratedRegex(@"^[\p{L} '\-]+$")]
    private static partial Regex NameRegex();
}
