using kraftvaerk.umbraco.blockfilter.Backend.Handlers;
using kraftvaerk.umbraco.blockfilter.Backend.Models;
using kraftvaerk.umbraco.blockfilter.Backend.Notifications;
using kraftvaerk.umbraco.blockfilter.Backend.Options;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services.Navigation;
using static Kraftvaerk.Umbraco.Blockfilter.Tests.Fakes;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace Kraftvaerk.Umbraco.Blockfilter.Tests;

public sealed class BlockFilterNotificationHandlerTests : IDisposable
{
    private const string DocType = "home";
    private const string Property = "gridContent";

    private readonly TempContentRoot _root = new();
    private readonly IDocumentNavigationQueryService _navigation = Substitute.For<IDocumentNavigationQueryService>();

    public void Dispose() => _root.Dispose();

    private async Task<List<string?>> Run(BlockCatalogueModel model)
    {
        var handler = new BlockFilterNotificationHandler(
            _root.Environment,
            NullLogger<BlockFilterNotificationHandler>.Instance,
            MsOptions.Create(new BlockFilterOptions()),
            _navigation);

        await handler.HandleAsync(new RemodelBlockCatalogueNotification(model), CancellationToken.None);
        return model.Blocks.Select(b => b.Alias).ToList();
    }

    private static BlockCatalogueModel Model(IUser? user = null, string? contentId = null, string contentTypeAlias = DocType, string editorAlias = Property) => new()
    {
        ContentTypeAlias = contentTypeAlias,
        EditorAlias = editorAlias,
        ContentId = contentId,
        User = user,
        Blocks = [Block("rteBlock"), Block("codeBlock"), Block("secretBlock")],
    };

    private void AncestorsOrSelf(Guid content, params Guid[] keys) =>
        _navigation.TryGetAncestorsOrSelfKeys(content, out Arg.Any<IEnumerable<Guid>>())
            .Returns(call =>
            {
                call[1] = keys.AsEnumerable();
                return true;
            });

    [Fact]
    public async Task Without_a_config_file_every_block_is_kept()
    {
        Assert.Equal(["rteBlock", "codeBlock", "secretBlock"], await Run(Model()));
    }

    [Fact]
    public async Task Without_a_content_type_alias_nothing_is_filtered()
    {
        _root.WriteConfig(DocType, Simple(Property, "rteBlock"));

        Assert.Equal(3, (await Run(Model(contentTypeAlias: ""))).Count);
    }

    [Fact]
    public async Task A_config_for_another_property_does_not_apply()
    {
        _root.WriteConfig(DocType, Simple("otherProperty", "rteBlock"));

        Assert.Equal(3, (await Run(Model())).Count);
    }

    [Fact]
    public async Task Mode_none_keeps_every_block()
    {
        _root.WriteConfig(DocType, new BlockFilterConfigModel { PropertyAlias = Property, Mode = "none" });

        Assert.Equal(3, (await Run(Model())).Count);
    }

    [Fact]
    public async Task Invalid_json_is_ignored()
    {
        _root.WriteRaw(DocType, "{ not json");

        Assert.Equal(3, (await Run(Model())).Count);
    }

    [Fact]
    public async Task Simple_mode_keeps_only_enabled_blocks_case_insensitively()
    {
        _root.WriteConfig(DocType, Simple("GRIDCONTENT", "RTEBLOCK", "secretBlock"));

        Assert.Equal(["rteBlock", "secretBlock"], await Run(Model()));
    }

    [Fact]
    public async Task Simple_mode_drops_blocks_whose_alias_could_not_be_resolved()
    {
        _root.WriteConfig(DocType, Simple(Property, "rteBlock"));
        var model = Model();
        model.Blocks.Add(new Block { ContentElementTypeKey = Guid.NewGuid().ToString(), Alias = null });

        Assert.Equal(["rteBlock"], await Run(model));
    }

    [Fact]
    public async Task Complex_mode_without_matching_rules_allows_the_block()
    {
        _root.WriteConfig(DocType, Complex(Property, Rule("deny", "codeBlock", 1, userGroup: "writer")));

        Assert.Equal(3, (await Run(Model(User("admin")))).Count);
    }

    [Fact]
    public async Task Complex_mode_deny_for_everyone_removes_the_block()
    {
        _root.WriteConfig(DocType, Complex(Property, Rule("deny", "secretBlock", 1)));

        Assert.Equal(["rteBlock", "codeBlock"], await Run(Model(User("editor"))));
    }

    [Fact]
    public async Task Complex_mode_highest_weight_wins()
    {
        _root.WriteConfig(DocType, Complex(Property,
            Rule("deny", "secretBlock", 1),
            Rule("allow", "secretBlock", 10, userGroup: "admin")));

        Assert.Contains("secretBlock", await Run(Model(User("admin"))));
        Assert.DoesNotContain("secretBlock", await Run(Model(User("editor"))));
    }

    [Fact]
    public async Task Complex_mode_a_heavier_deny_beats_a_lighter_allow()
    {
        _root.WriteConfig(DocType, Complex(Property,
            Rule("allow", "codeBlock", 5, userGroup: "admin"),
            Rule("deny", "codeBlock", 50)));

        Assert.DoesNotContain("codeBlock", await Run(Model(User("admin"))));
    }

    [Fact]
    public async Task Complex_mode_without_a_user_only_everyone_rules_apply()
    {
        _root.WriteConfig(DocType, Complex(Property,
            Rule("deny", "codeBlock", 1, userGroup: "admin"),
            Rule("deny", "secretBlock", 1)));

        Assert.Equal(["rteBlock", "codeBlock"], await Run(Model(user: null)));
    }

    [Fact]
    public async Task Complex_mode_node_scoped_rule_applies_to_the_node_and_its_descendants()
    {
        var site = Guid.NewGuid();
        var page = Guid.NewGuid();
        AncestorsOrSelf(page, page, site);
        _root.WriteConfig(DocType, Complex(Property, Rule("deny", "codeBlock", 1, rootNode: site.ToString())));

        Assert.DoesNotContain("codeBlock", await Run(Model(User("admin"), contentId: page.ToString())));
    }

    [Fact]
    public async Task Complex_mode_node_scoped_rule_does_not_apply_elsewhere()
    {
        var otherSite = Guid.NewGuid();
        var page = Guid.NewGuid();
        var site = Guid.NewGuid();
        AncestorsOrSelf(page, page, site);
        _root.WriteConfig(DocType, Complex(Property, Rule("deny", "codeBlock", 1, rootNode: otherSite.ToString())));

        Assert.Contains("codeBlock", await Run(Model(User("admin"), contentId: page.ToString())));
    }

    [Fact]
    public async Task Complex_mode_node_scoped_rule_is_ignored_when_the_content_id_is_unknown()
    {
        _root.WriteConfig(DocType, Complex(Property, Rule("deny", "codeBlock", 1, rootNode: Guid.NewGuid().ToString())));

        Assert.Contains("codeBlock", await Run(Model(User("admin"), contentId: "not-a-guid")));
    }

    [Theory]
    [InlineData("any")]
    [InlineData("")]
    public async Task Complex_mode_any_or_blank_node_applies_everywhere(string rootNode)
    {
        _root.WriteConfig(DocType, Complex(Property, Rule("deny", "codeBlock", 1, rootNode: rootNode)));

        Assert.DoesNotContain("codeBlock", await Run(Model(User("admin"), contentId: Guid.NewGuid().ToString())));
    }
}
