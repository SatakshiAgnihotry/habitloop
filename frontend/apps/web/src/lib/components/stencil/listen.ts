export function listen<T>(
	el: HTMLElement | undefined,
	name: string,
	handler: ((detail: T) => void) | undefined
): (() => void) | undefined {
	if (!el || !handler) return undefined;
	const fn = (event: Event) => handler((event as CustomEvent<T>).detail);
	el.addEventListener(name, fn);
	return () => el.removeEventListener(name, fn);
}
