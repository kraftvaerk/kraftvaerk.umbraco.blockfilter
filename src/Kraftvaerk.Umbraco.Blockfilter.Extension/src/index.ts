
import { ManifestBase, UmbConditionConfigBase, UmbEntryPointOnInit, UmbExtensionRegistry } from '@umbraco-cms/backoffice/extension-api';


import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';
import { ManifestModal } from '@umbraco-cms/backoffice/modal';
import { ManifestWorkspaceView } from '@umbraco-cms/backoffice/workspace';
import { OpenAPI, BlockfilterClient } from './blockfilter-api/index.ts';

const modalAlias = 'Umb.Modal.BlockCatalogue';
const manifests: ManifestModal[] = [
  {
    type: 'modal',
    // This alias is the key. We're overriding the core catalogue by reusing its alias.
    // If the alias ever changes upstream, update this to match.
    alias: modalAlias,

    name: 'Block Catalogue Modal Extension',
    elementName: 'umb-block-catalogue-modal-extend',
    js: () => import('./elements/UmbBlockCatalogueModalElementExtension.ts'),
    // Make sure we win registration ordering if both exist:
    weight: -10000,

  },
];

const settingsTabManifest: ManifestWorkspaceView = {
  type: 'workspaceView',
  alias: 'Kraftvaerk.Blockfilter.WorkspaceView.SettingsTab',
  name: 'BlockFilter Settings Tab',
  element: () => import('./elements/BlockFilterSettingsTabView.ts'),
  weight: 100,
  meta: {
    label: 'BlockFilter',
    pathname: 'blockfilter',
    icon: 'icon-filter',
  },
  conditions: [
    {
      alias: 'Umb.Condition.WorkspaceAlias',
      match: 'Umb.Workspace.DocumentType',
    },
  ],
};

export const onInit: UmbEntryPointOnInit = async (_host, extensionRegistry) => {
  _host.consumeContext(UMB_AUTH_CONTEXT, (authContext) => {
    if (!authContext) return;

    // Umbraco-compat: getServerUrl()/getLatestToken() were removed from UMB_AUTH_CONTEXT in Umbraco 19
    // (cookie-based auth). getOpenApiConfiguration() exists on 17, 18 and 19: on 17/18 its token()
    // resolves the bearer token, on 19 it resolves undefined and the auth cookie is sent instead.
    const apiConfig = authContext.getOpenApiConfiguration();
    OpenAPI.BASE = apiConfig.base ?? '';
    OpenAPI.WITH_CREDENTIALS = true;
    OpenAPI.CREDENTIALS = apiConfig.credentials ?? 'same-origin';
    // A resolver, so every request gets a fresh token rather than the one captured at startup
    // (which may expire during long editing sessions).
    OpenAPI.TOKEN = async () => (await apiConfig.token()) ?? '';

    (async () => {
      try {
        const client = new BlockfilterClient(OpenAPI);
        const settings = await client.v1.getBlockfilterSettings();
        if (settings.enableSettingsTab === true) {
          extensionRegistry.register(settingsTabManifest);
        }
      } catch {
        // Settings fetch failed – proceed without the settings tab
      }

      // Umbraco doesn't provide a "overwrites" mechanism for modals, so we poll
      // until the core extension appears, then replace it with ours.
      removeAndRegister(extensionRegistry, 0);
    })();
  });
};

const MAX_POLL_ATTEMPTS = 30; // 30 × 200 ms = 6 seconds max wait

function removeAndRegister(extensionRegistry : UmbExtensionRegistry<ManifestBase, UmbConditionConfigBase<string>, ManifestBase>, attempts: number) {
  if (attempts >= MAX_POLL_ATTEMPTS) {
    console.error(
      `BlockFilter: '${modalAlias}' was not found in the extension registry after ${MAX_POLL_ATTEMPTS} attempts. The block catalogue override will not be applied.`,
    );
    return;
  }

  setTimeout(() => {
    const blockCatalogueExtension = extensionRegistry.getByAlias(modalAlias);

    if(!blockCatalogueExtension) {
      removeAndRegister(extensionRegistry, attempts + 1);
    }
    else {
      extensionRegistry.unregister(blockCatalogueExtension.alias);
      extensionRegistry.registerMany(manifests);
    }
  }, 200);
}
