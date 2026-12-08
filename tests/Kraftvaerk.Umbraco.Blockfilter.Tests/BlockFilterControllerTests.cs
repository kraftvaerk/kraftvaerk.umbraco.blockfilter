using System.Text.Json;
using kraftvaerk.umbraco.blockfilter.Backend.Controllers;
using kraftvaerk.umbraco.blockfilter.Backend.Models;
using kraftvaerk.umbraco.blockfilter.Backend.Notifications;
using kraftvaerk.umbraco.blockfilter.Backend.Options;
using Kraftvaerk.Umbraco.Blockfilter.Backend.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using static Kraftvaerk.Umbraco.Blockfilter.Tests.Fakes;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace Kraftvaerk.Umbraco.Blockfilter.Tests;

public sealed class BlockFilterControllerTests : IDisposable
{
    private readonly TempContentRoot _root = new();
    private readonly ICoreScopeProvider _scopeProvider = Substitute.For<ICoreScopeProvider>();
    private readonly ICoreScope _scope = Substitute.For<ICoreScope>();
    private readonly IScopedNotificationPublisher _publisher = Substitute.For<IScopedNotificationPublisher>();
    private readonly IBackOfficeSecurityAccessor _security = Substitute.For<IBackOfficeSecurityAccessor>();
    private readonly IContentTypeService _contentTypes = Substitute.For<IContentTypeService>();
    private readonly IUserGroupService _userGroups = Substitute.For<IUserGroupService>();
    private readonly IDocumentNavigationQueryService _navigation = Substitute.For<IDocumentNavigationQueryService>();
    private readonly IContentService _contentService = Substitute.For<IContentService>();
    private readonly IIdKeyMap _idKeyMap = Substitute.For<IIdKeyMap>();

    public BlockFilterControllerTests()
    {
        _scopeProvider.CreateCoreScope().ReturnsForAnyArgs(_scope);
        _scope.Notifications.Returns(_publisher);

        // NSubstitute would otherwise auto-create content types, groups and content for unknown keys.
        _contentTypes.Get(Arg.Any<Guid>()).Returns((IContentType?)null);
        _contentTypes.Get(Arg.Any<string>()).Returns((IContentType?)null);
        _userGroups.GetAsync(Arg.Any<Guid>()).Returns(Task.FromResult<IUserGroup?>(null));
        _userGroups.GetAsync(Arg.Any<string>()).Returns(Task.FromResult<IUserGroup?>(null));
        _contentService.GetById(Arg.Any<int>()).Returns((IContent?)null);
        _idKeyMap.GetIdForKey(Arg.Any<Guid>(), Arg.Any<UmbracoObjectTypes>()).Returns(Attempt<int>.Fail());
    }

    public void Dispose() => _root.Dispose();

    private BlockFilterController Controller(BlockFilterOptions? options = null) =>
        new(
            _scopeProvider,
            _security,
            _contentTypes,
            _userGroups,
            NullLogger<BlockFilterController>.Instance,
            MsOptions.Create(options ?? new BlockFilterOptions()),
            _root.Environment,
            _navigation,
            _contentService,
            _idKeyMap)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

    private IContentType ContentType(string alias, Guid? key = null)
    {
        var type = Substitute.For<IContentType>();
        type.Alias.Returns(alias);
        type.Key.Returns(key ?? Guid.NewGuid());
        _contentTypes.Get(type.Key).Returns(type);
        _contentTypes.Get(alias).Returns(type);
        return type;
    }

    private IUserGroup UserGroup(string alias)
    {
        var group = Substitute.For<IUserGroup>();
        var key = Guid.NewGuid();
        group.Alias.Returns(alias);
        group.Key.Returns(key);
        _userGroups.GetAsync(key).Returns(group);
        _userGroups.GetAsync(alias).Returns(group);
        return group;
    }

    private static IContent Content(string name, string contentTypeAlias, int id)
    {
        var contentType = Substitute.For<ISimpleContentType>();
        contentType.Alias.Returns(contentTypeAlias);
        var content = Substitute.For<IContent>();
        content.Key.Returns(Guid.NewGuid());
        content.Id.Returns(id);
        content.Name.Returns(name);
        content.ContentType.Returns(contentType);
        return content;
    }

    // ── settings ────────────────────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GetSettings_reports_whether_the_settings_tab_is_enabled(bool enabled)
    {
        var result = Assert.IsType<OkObjectResult>(Controller(new BlockFilterOptions { EnableSettingsTab = enabled }).GetSettings());

        Assert.Equal(enabled, Assert.IsType<BlockFilterSettingsModel>(result.Value).EnableSettingsTab);
    }

    // ── remodel ─────────────────────────────────────────────

    [Fact]
    public async Task Remodel_resolves_aliases_and_returns_what_the_handlers_left()
    {
        var rte = ContentType("rteBlock");
        var code = ContentType("codeBlock");
        var home = ContentType("home");
        var user = User("admin");
        var backOfficeSecurity = Substitute.For<IBackOfficeSecurity>();
        backOfficeSecurity.CurrentUser.Returns(user);
        _security.BackOfficeSecurity.Returns(backOfficeSecurity);

        BlockCatalogueModel? seen = null;
        _publisher.PublishCancelableAsync(Arg.Any<ICancelableNotification>()).Returns(call =>
        {
            var notification = call.Arg<ICancelableNotification>() as RemodelBlockCatalogueNotification;
            seen = notification!.Model;
            seen.Blocks = seen.Blocks.Where(b => b.Alias == "rteBlock").ToList();
            return Task.FromResult(false);
        });

        var model = new BlockCatalogueModel
        {
            ContentTypeId = home.Key.ToString(),
            EditorAlias = "gridContent",
            Blocks =
            [
                new Block { ContentElementTypeKey = rte.Key.ToString() },
                new Block { ContentElementTypeKey = code.Key.ToString() },
            ],
        };

        var result = Assert.IsType<OkObjectResult>(await Controller().Remodel(model, CancellationToken.None));

        Assert.NotNull(seen);
        Assert.Equal("home", seen!.ContentTypeAlias);
        Assert.Same(user, seen.User);
        var returned = Assert.IsType<BlockCatalogueModel>(result.Value);
        Assert.Equal([rte.Key.ToString()], returned.Blocks.Select(b => b.ContentElementTypeKey));
        _scope.Received(1).Complete();
    }

    [Fact]
    public async Task Remodel_skips_blocks_with_invalid_keys_without_failing()
    {
        var model = new BlockCatalogueModel
        {
            Blocks = [new Block { ContentElementTypeKey = "nope" }, new Block { ContentElementTypeKey = "" }],
        };

        var result = Assert.IsType<OkObjectResult>(await Controller().Remodel(model, CancellationToken.None));

        Assert.All(Assert.IsType<BlockCatalogueModel>(result.Value).Blocks, b => Assert.Null(b.Alias));
    }

    [Fact]
    public async Task Remodel_returns_conflict_when_a_handler_cancels()
    {
        _publisher.PublishCancelableAsync(Arg.Any<ICancelableNotification>()).Returns(call =>
        {
            call.Arg<ICancelableNotification>().Cancel = true;
            return Task.FromResult(true);
        });

        var result = await Controller().Remodel(new BlockCatalogueModel(), CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        _scope.DidNotReceive().Complete();
    }

    // ── configuration ───────────────────────────────────────

    [Fact]
    public async Task Configuration_is_stored_by_alias_and_served_by_key()
    {
        var home = ContentType("home");
        var rte = ContentType("rteBlock");
        var secret = ContentType("secretBlock");
        var admin = UserGroup("admin");
        var siteRoot = Guid.NewGuid().ToString();

        var request = new List<BlockFilterApiConfigModel>
        {
            new()
            {
                PropertyAlias = "gridContent",
                Mode = "simple",
                Simple = new BlockFilterApiSimpleConfig { EnabledBlockKeys = [rte.Key.ToString()] },
            },
            new()
            {
                PropertyAlias = "blocks",
                Mode = "complex",
                Complex = new BlockFilterApiComplexConfig
                {
                    Rules =
                    [
                        new BlockFilterApiRule { Type = "deny", BlockKey = secret.Key.ToString(), UserGroup = "everyone", Weight = 1, RootNode = "" },
                        new BlockFilterApiRule { Type = "allow", BlockKey = secret.Key.ToString(), UserGroup = admin.Key.ToString(), Weight = 10, RootNode = siteRoot },
                    ],
                },
            },
        };

        var controller = Controller();
        Assert.IsType<OkObjectResult>(await controller.SaveConfiguration(home.Key.ToString(), request));

        // On disk: aliases only, so rules survive across environments with different keys.
        var onDisk = JsonSerializer.Deserialize<List<BlockFilterConfigModel>>(_root.ReadRaw("home"))!;
        Assert.Equal(["rteBlock"], onDisk[0].Simple!.EnabledBlocks);
        Assert.Equal(["secretBlock", "secretBlock"], onDisk[1].Complex!.Rules.Select(r => r.Block));
        Assert.Equal(["everyone", "admin"], onDisk[1].Complex!.Rules.Select(r => r.UserGroup));
        Assert.Equal(["any", siteRoot], onDisk[1].Complex!.Rules.Select(r => r.RootNode));

        // Served back to the UI with keys.
        var served = Assert.IsType<List<BlockFilterApiConfigModel>>(
            Assert.IsType<OkObjectResult>(await controller.GetConfiguration(home.Key.ToString())).Value);
        Assert.Equal([rte.Key.ToString()], served[0].Simple!.EnabledBlockKeys);
        Assert.Equal(["everyone", admin.Key.ToString()], served[1].Complex!.Rules.Select(r => r.UserGroup));
        Assert.All(served[1].Complex!.Rules, r => Assert.Equal(secret.Key.ToString(), r.BlockKey));
    }

    [Fact]
    public async Task GetConfiguration_without_a_file_returns_an_empty_list()
    {
        var home = ContentType("home");

        var result = Assert.IsType<ContentResult>(await Controller().GetConfiguration(home.Key.ToString()));

        Assert.Equal("[]", result.Content);
    }

    [Theory]
    [InlineData("../../appsettings")]
    [InlineData("home")]
    public async Task Configuration_endpoints_reject_keys_that_are_not_guids(string key)
    {
        var controller = Controller();

        Assert.IsType<BadRequestObjectResult>(await controller.GetConfiguration(key));
        Assert.IsType<BadRequestObjectResult>(await controller.SaveConfiguration(key, []));
    }

    [Fact]
    public async Task SaveConfiguration_for_an_unknown_document_type_is_rejected()
    {
        var result = await Controller().SaveConfiguration(Guid.NewGuid().ToString(), []);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(Directory.GetFiles(_root.StorageDir));
    }

    // ── root nodes ──────────────────────────────────────────

    [Fact]
    public void GetRootNodes_lists_root_nodes_and_children_of_configured_parents_filtered_by_document_type()
    {
        var siteA = Content("Site A", "siteRoot", 10);
        var settings = Content("Settings", "settingsFolder", 11);
        var container = Content("Sites", "container", 12);
        var siteB = Content("Site B", "siteRoot", 13);

        IEnumerable<Guid> rootKeys = [siteA.Key, settings.Key, container.Key];
        _navigation.TryGetRootKeys(out Arg.Any<IEnumerable<Guid>>()).Returns(call =>
        {
            call[0] = rootKeys;
            return true;
        });
        foreach (var content in new[] { siteA, settings, container })
        {
            // Read the substitute's values before configuring another call (NSubstitute ordering rule).
            var (key, id) = (content.Key, content.Id);
            var attempt = Attempt.Succeed(id);
            _idKeyMap.GetIdForKey(key, UmbracoObjectTypes.Document).Returns(attempt);
            _contentService.GetById(id).Returns(content);
        }

        var containerKey = container.Key;
        var containerId = container.Id;
        var containerAttempt = Attempt.Succeed(containerId);
        _idKeyMap.GetIdForKey(containerKey, UmbracoObjectTypes.Document).Returns(containerAttempt);
#if NET11_0_OR_GREATER
        // Umbraco-compat: Umbraco 19 only has the GetPagedChildren overload with propertyAliases.
        _contentService.GetPagedChildren(containerId, 0, int.MaxValue, out Arg.Any<long>(), Arg.Any<string[]?>(), Arg.Any<global::Umbraco.Cms.Core.Persistence.Querying.IQuery<IContent>?>(), Arg.Any<Ordering?>(), Arg.Any<bool>())
            .Returns([siteB, siteA]);
#else
        // The package compiles against 17.0.0, which only has this overload (obsolete from 17.x on).
#pragma warning disable CS0618
        _contentService.GetPagedChildren(containerId, 0, int.MaxValue, out Arg.Any<long>())
            .Returns([siteB, siteA]);
#pragma warning restore CS0618
#endif

        var options = new BlockFilterOptions
        {
            AllowedBlockPlacementParentContentIds = [containerKey, Guid.NewGuid()],
            AllowedDocumentTypeAliases = ["SITEROOT"],
        };

        var result = Assert.IsType<OkObjectResult>(Controller(options).GetRootNodes());
        var nodes = Assert.IsAssignableFrom<IEnumerable<BlockFilterRootNodeModel>>(result.Value).ToList();

        // siteA appears once even though it is both a root node and a child of the container.
        // A configured parent that does not exist is skipped.
        Assert.Equal(["Site A", "Site B"], nodes.Select(n => n.Name));
        Assert.Equal([siteA.Key.ToString(), siteB.Key.ToString()], nodes.Select(n => n.Key));
    }
}
