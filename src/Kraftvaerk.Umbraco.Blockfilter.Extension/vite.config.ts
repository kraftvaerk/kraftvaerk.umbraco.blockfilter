import { defineConfig } from "vite";

const outDir = process.env.OUT_DIR || './../Kraftvaerk.Umbraco.Blockfilter/wwwroot/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend';

export default defineConfig({
    build: {
        lib: {
            entry: "src/index.ts",
            formats: ["es"],
            fileName: "dist",
        },
        outDir,
        emptyOutDir: true,
        sourcemap: true,
        rollupOptions: {
            external: [/^@umbraco/],
        },
    },
});
