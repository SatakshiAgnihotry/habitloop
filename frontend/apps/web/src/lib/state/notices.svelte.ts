import { errorText } from '$lib/api/client';

export interface Notice {
	id: number;
	kind: 'success' | 'error' | 'info';
	text: string;
}

class NoticesState {
	items = $state<Notice[]>([]);
	private nextId = 1;

	push(kind: Notice['kind'], text: string, ms = kind === 'error' ? 8000 : 4000) {
		const id = this.nextId++;
		this.items = [...this.items, { id, kind, text }];
		setTimeout(() => this.dismiss(id), ms);
	}

	success(text: string) {
		this.push('success', text);
	}

	error(error: unknown) {
		this.push('error', errorText(error));
	}

	dismiss(id: number) {
		this.items = this.items.filter((n) => n.id !== id);
	}
}

export const notices = new NoticesState();
