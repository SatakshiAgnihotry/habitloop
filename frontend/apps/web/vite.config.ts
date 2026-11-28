import adapter from '@sveltejs/adapter-static';
import { sveltekit } from '@sveltejs/kit/vite';
import { defineConfig } from 'vite';

const api = { '/api': { target: 'http://localhost:8080', changeOrigin: false } };

export default defineConfig({
	plugins: [
		sveltekit({
			compilerOptions: {
				runes: ({ filename }) =>
					filename.split(/[/\\]/).includes('node_modules') ? undefined : true
			},
			adapter: adapter({ fallback: 'index.html' })
		})
	],
	ssr: {
		noExternal: ['@habitloop/ui']
	},
	server: { proxy: api },
	preview: { proxy: api }
});
