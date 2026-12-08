using System.Text.Json;
using kraftvaerk.umbraco.blockfilter.Backend.Models;
using kraftvaerk.umbraco.blockfilter.Backend.Options;
using Microsoft.AspNetCore.Hosting;
using NSubstitute;
using Umbraco.Cms.Core.Models.Membership;

namespace Kraftvaerk.Umbraco.Blockfilter.Tests;

/// <summary>A throw-away content root with a <c>blockfilter/</c> storage folder.</summary>
internal sealed class TempContentRoot : IDisposable
{
    public TempContentRoot()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "blockfilter-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(StorageDir);
        Environment = Substitute.For<IWebHostEnvironment>();
        Environment.ContentRootPath.Returns(Path);
    }

    public string Path { get; }

    public string StorageDir => System.IO.Path.Combine(Path, new BlockFilterOptions().StoragePath);

    public IWebHostEnvironment Environment { get; }

    public void WriteConfig(string documentTypeAlias, params BlockFilterConfigModel[] configs) =>
        File.WriteAllText(System.IO.Path.Combine(StorageDir, documentTypeAlias + ".json"), JsonSerializer.Serialize(configs));

    public void WriteRaw(string documentTypeAlias, string json) =>
        File.WriteAllText(System.IO.Path.Combine(StorageDir, documentTypeAlias + ".json"), json);

    public string ReadRaw(string documentTypeAlias) =>
        File.ReadAllText(System.IO.Path.Combine(StorageDir, documentTypeAlias + ".json"));

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch { /* best effort */ }
    }
}

internal static class Fakes
{
    public static IUser User(params string[] groupAliases)
    {
        var groups = groupAliases.Select(alias =>
        {
            var group = Substitute.For<IReadOnlyUserGroup>();
            group.Alias.Returns(alias);
            return group;
        }).ToList();

        var user = Substitute.For<IUser>();
        user.Groups.Returns(groups);
        return user;
    }

    public static Block Block(string alias) => new()
    {
        ContentElementTypeKey = Guid.NewGuid().ToString(),
        Alias = alias,
    };

    public static BlockFilterConfigModel Simple(string propertyAlias, params string[] enabledBlocks) => new()
    {
        PropertyAlias = propertyAlias,
        Mode = "simple",
        Simple = new BlockFilterSimpleConfig { EnabledBlocks = enabledBlocks.ToList() },
    };

    public static BlockFilterConfigModel Complex(string propertyAlias, params BlockFilterRule[] rules) => new()
    {
        PropertyAlias = propertyAlias,
        Mode = "complex",
        Complex = new BlockFilterComplexConfig { Rules = rules.ToList() },
    };

    public static BlockFilterRule Rule(string type, string block, int weight, string userGroup = "everyone", string rootNode = "any") => new()
    {
        Type = type,
        Block = block,
        Weight = weight,
        UserGroup = userGroup,
        RootNode = rootNode,
    };
}
