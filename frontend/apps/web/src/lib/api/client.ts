import type { ApiResponse } from '$lib/types';

export class ApiError extends Error {
	constructor(
		readonly status: number,
		message: string,
		readonly errors: string[] = []
	) {
		super(message);
		this.name = 'ApiError';
	}
}

export interface RequestOptions {
	method?: 'GET' | 'POST' | 'PUT' | 'DELETE';
	body?: unknown;
	communityId?: string | null;
	auth?: boolean;
	signal?: AbortSignal;
}

interface ApiConfig {
	baseUrl: string;
	getToken: () => string | null;
	onUnauthorized: () => void;
	fetch: typeof fetch;
}

const config: ApiConfig = {
	baseUrl: '/api',
	getToken: () => null,
	onUnauthorized: () => {},
	fetch: (...args) => globalThis.fetch(...args)
};

export function configureApi(options: Partial<ApiConfig>) {
	Object.assign(config, options);
}

const STATUS_TEXT: Record<number, string> = {
	0: 'Cannot reach the server. Is it running?',
	401: 'Please log in again.',
	403: 'You are not allowed to do that.',
	404: 'Not found.',
	409: 'That already exists.',
	500: 'Something went wrong on the server.',
	503: 'That part of HabitLoop is not running right now.'
};

function fallbackMessage(status: number): string {
	return STATUS_TEXT[status] ?? `Request failed (${status}).`;
}

export async function api<T>(path: string, options: RequestOptions = {}): Promise<T> {
	const headers: Record<string, string> = { Accept: 'application/json' };
	if (options.body !== undefined) headers['Content-Type'] = 'application/json';

	const useAuth = options.auth !== false;
	const token = useAuth ? config.getToken() : null;
	if (token) headers.Authorization = `Bearer ${token}`;
	if (options.communityId) headers['X-Community-Id'] = options.communityId;

	let response: Response;
	try {
		response = await config.fetch(`${config.baseUrl}${path}`, {
			method: options.method ?? 'GET',
			headers,
			body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
			signal: options.signal
		});
	} catch (error) {
		if (error instanceof DOMException && error.name === 'AbortError') throw error;
		throw new ApiError(0, fallbackMessage(0));
	}

	let body: ApiResponse<T> | null;
	try {
		body = (await response.json()) as ApiResponse<T>;
	} catch {
		body = null;
	}

	if (!response.ok || !body || body.success === false) {
		if (response.status === 401 && useAuth && token) config.onUnauthorized();
		throw new ApiError(
			response.status,
			body?.message || fallbackMessage(response.status),
			body?.errors ?? []
		);
	}
	return body.data as T;
}

export function errorText(error: unknown): string {
	if (error instanceof ApiError) {
		return error.errors.length ? `${error.message} ${error.errors.join(' ')}` : error.message;
	}
	return error instanceof Error ? error.message : String(error);
}
