using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using kraftvaerk.umbraco.blockfilter.Backend.Controllers;

namespace Kraftvaerk.Umbraco.Blockfilter.Tests;

/// <summary>
/// The net10.0 build is compiled against Umbraco 17.0.0 but must also run on Umbraco 18, where some
/// members moved (e.g. IContentService.GetById(Guid) to IContentServiceBase&lt;T&gt;). Such a move only
/// shows up at runtime as MissingMethodException, so resolve every type and member the package
/// references against the Umbraco version this test run uses (see UmbracoCmsVersion in the csproj).
/// </summary>
public class BinaryCompatibilityTests
{
    [Fact]
    public void Every_referenced_type_and_member_exists_in_the_Umbraco_version_under_test()
    {
        var assembly = typeof(BlockFilterController).Assembly;
        var module = assembly.ManifestModule;

        using var stream = File.OpenRead(assembly.Location);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();

        var failures = new List<string>();

        foreach (var handle in metadata.TypeReferences)
        {
            var typeRef = metadata.GetTypeReference(handle);
            var name = $"{metadata.GetString(typeRef.Namespace)}.{metadata.GetString(typeRef.Name)}";
            try
            {
                module.ResolveType(MetadataTokens.GetToken(handle));
            }
            catch (Exception ex) when (ex is TypeLoadException or FileNotFoundException or BadImageFormatException)
            {
                failures.Add($"type {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        var resolved = 0;
        foreach (var handle in metadata.MemberReferences)
        {
            var memberRef = metadata.GetMemberReference(handle);
            var name = metadata.GetString(memberRef.Name);
            try
            {
                module.ResolveMember(MetadataTokens.GetToken(handle));
                resolved++;
            }
            catch (ArgumentException)
            {
                // Members of open generic types need the generic context of the caller; their declaring
                // type is still covered by the type reference check above.
            }
            catch (Exception ex) when (ex is MissingMemberException or TypeLoadException or FileNotFoundException)
            {
                failures.Add($"member {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        var umbracoVersion = typeof(global::Umbraco.Cms.Core.Services.IContentService).Assembly.GetName().Version;
        Assert.True(failures.Count == 0,
            $"Not resolvable against Umbraco.Core {umbracoVersion}:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        Assert.True(resolved > 50, $"Expected to resolve the package's member references, resolved {resolved}.");
    }
}
