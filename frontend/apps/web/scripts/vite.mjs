// Runs Vite (`node scripts/vite.mjs build|dev|preview`) from a folder path with an upper-case drive letter.
//
// Why: on Windows a terminal can report the folder as "c:\..." while Node resolves packages as "C:\...". The
// bundler then sees SvelteKit's files under two spellings and bundles them twice, so a `redirect()` thrown in a
// load function isn't recognised and the app shows "Internal Error". Changing folder inside vite.config.ts is too
// late (Vite has already loaded the config), so this small launcher fixes it first. On Linux/Docker it just runs Vite.
import { spawnSync } from 'node:child_process';
import { createRequire } from 'node:module';
import path from 'node:path';

const require = createRequire(import.meta.url);
const viteBin = path.join(path.dirname(require.resolve('vite/package.json')), 'bin', 'vite.js');

const cwd =
	process.platform === 'win32'
		? process.cwd().replace(/^[a-z]:/, (drive) => drive.toUpperCase())
		: process.cwd();

const result = spawnSync(process.execPath, [viteBin, ...process.argv.slice(2)], {
	cwd,
	stdio: 'inherit'
});
process.exit(result.status ?? 1);
