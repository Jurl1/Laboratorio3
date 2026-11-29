using Lab3.Web.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Lab3.Web.Services;

public static class ReviewRules
{
    public const int MinBodyLength = 10;

    /// <summary>El texto es opcional, pero si se escribe tiene que tener al menos 10 caracteres.</summary>
    public static void ValidateBody(ReviewFormViewModel input, ModelStateDictionary modelState)
    {
        var body = input.Body?.Trim() ?? "";
        if (body.Length is > 0 and < MinBodyLength)
            modelState.AddModelError(nameof(input.Body), $"Si escribís una review, que tenga al menos {MinBodyLength} caracteres. O dejala vacía para guardar solo el puntaje.");
    }
}
