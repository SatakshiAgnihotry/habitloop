import { Config } from '@stencil/core';

// Same output targets as the Recipe Planner's recipe-ui:
//  - dist-custom-elements: one importable, auto-defining module per tag (the SvelteKit wrappers import these)
//  - dist + loader: lazy-loading bundle (used by the www demo page)
//  - docs-readme: regenerates each component's readme.md
//  - www: `npm start` serves src/index.html with every component on one page
export const config: Config = {
  namespace: 'habitloop-ui',
  outputTargets: [
    {
      type: 'dist',
      esmLoaderPath: '../loader',
    },
    {
      type: 'dist-custom-elements',
      customElementsExportBehavior: 'auto-define-custom-elements',
      externalRuntime: false,
    },
    {
      type: 'docs-readme',
    },
    {
      type: 'www',
      serviceWorker: null,
    },
  ],
};
