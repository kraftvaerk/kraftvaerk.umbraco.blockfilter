using Umbraco.Cms.Core.Composing;

namespace kraftvaerk.umbraco.blockfilter.Backend.OpenApi;

/// <summary>
/// Registers a back-office OpenAPI document across Umbraco 17 (Swashbuckle) and
/// Umbraco 18+ (Microsoft.AspNetCore.OpenApi).
///
/// Umbraco-compat: 17 and 18 both run on net10.0, so the difference cannot be split by target
/// framework. Every code path uses pure System.Linq.Expressions reflection so no Swashbuckle or
/// 18-specific type tokens appear in any IL class declaration, preventing TypeLoadException during
/// Umbraco's assembly type-scan on whichever version is running. Umbraco 19 (net11.0) uses the
/// same Microsoft.AspNetCore.OpenApi path as 18.
/// </summary>
public static partial class UmbracoBackOfficeOpenApi
{
    /// <summary>
    /// Registers a back-office OpenAPI document described by <paramref name="document"/>.
    /// Safe to call from any <see cref="IComposer"/>.
    /// </summary>
    public static void Register(IUmbracoBuilder builder, BackOfficeApiDocumentOptions document)
    {
        // Umbraco-compat: Swashbuckle is only present on Umbraco 17.
        if (IsSwashbucklePresent())
            RegisterSwashbuckle(builder, document);
        else
            RegisterNewOpenApi(builder, document);
    }

    /// <summary>Convenience overload for simple title-only registrations.</summary>
    public static void Register(IUmbracoBuilder builder, string documentName, string title) =>
        Register(builder, new BackOfficeApiDocumentOptions(documentName, title));
}
