<script lang="ts">
	import { communities } from '$lib/api/habitloop';
	import { ACTIVITY_CATEGORIES } from '$lib/types';
	import type { Community, Visibility } from '$lib/types';
	import { hasErrors, validateCommunity, validateInviteCode } from '$lib/validation';
	import ErrorMessage from './ErrorMessage.svelte';

	let { ondone }: { ondone: (community: Community, how: 'joined' | 'created') => void } = $props();

	let code = $state('');
	let codeTouched = $state(false);
	let joining = $state(false);
	let joinError = $state<unknown>(null);
	const codeErrors = $derived(validateInviteCode(code));

	async function joinByCode(event: SubmitEvent) {
		event.preventDefault();
		codeTouched = true;
		if (hasErrors(codeErrors)) return;
		joining = true;
		joinError = null;
		try {
			const joined = await communities.joinByCode(code.trim().toUpperCase());
			code = '';
			codeTouched = false;
			ondone(joined, 'joined');
		} catch (error) {
			joinError = error;
		} finally {
			joining = false;
		}
	}

	let name = $state('');
	let description = $state('');
	let category = $state('');
	let visibility = $state<Visibility>('Public');
	let createTouched = $state(false);
	let creating = $state(false);
	let createError = $state<unknown>(null);
	const createErrors = $derived(validateCommunity({ name, description }));

	async function create(event: SubmitEvent) {
		event.preventDefault();
		createTouched = true;
		if (hasErrors(createErrors)) return;
		creating = true;
		createError = null;
		try {
			const created = await communities.create({
				name: name.trim(),
				description: description.trim() || null,
				category: (category || null) as Community['category'],
				visibility
			});
			name = '';
			description = '';
			category = '';
			createTouched = false;
			ondone(created, 'created');
		} catch (error) {
			createError = error;
		} finally {
			creating = false;
		}
	}
</script>

<div class="forms">
	<form class="card stack" onsubmit={joinByCode} novalidate aria-label="Join by invite code">
		<h3>Join with an invite code</h3>
		<p class="muted small">Private communities share an 8-character code with their members.</p>
		<label class="field">
			<span>Invite code</span>
			<input
				type="text"
				bind:value={code}
				placeholder="K7Q2MX9A"
				autocomplete="off"
				class="code"
				onblur={() => (codeTouched = true)}
			/>
		</label>
		{#if codeTouched && codeErrors.inviteCode}<p class="error">{codeErrors.inviteCode}</p>{/if}
		<ErrorMessage error={joinError} />
		<button type="submit" disabled={joining}>{joining ? 'Joining…' : 'Join'}</button>
	</form>

	<form class="card stack" onsubmit={create} novalidate aria-label="Create a community">
		<h3>Create a community</h3>
		<label class="field">
			<span>Name</span>
			<input type="text" bind:value={name} placeholder="Pune Runners" maxlength="80" />
		</label>
		{#if createTouched && createErrors.name}<p class="error">{createErrors.name}</p>{/if}
		<label class="field">
			<span>Description <span class="hint">(optional)</span></span>
			<textarea rows="2" bind:value={description} maxlength="500"></textarea>
		</label>
		{#if createTouched && createErrors.description}<p class="error">
				{createErrors.description}
			</p>{/if}
		<label class="field">
			<span>Category <span class="hint">(optional)</span></span>
			<select bind:value={category}>
				<option value="">Any</option>
				{#each ACTIVITY_CATEGORIES as c (c)}
					<option value={c}>{c}</option>
				{/each}
			</select>
		</label>
		<fieldset>
			<legend>Who can join?</legend>
			<label class="radio">
				<input type="radio" name="community-visibility" value="Public" bind:group={visibility} /> Public:
				anyone can join
			</label>
			<label class="radio">
				<input type="radio" name="community-visibility" value="Private" bind:group={visibility} /> Private:
				invite code only
			</label>
		</fieldset>
		<ErrorMessage error={createError} />
		<button type="submit" disabled={creating}>{creating ? 'Creating…' : 'Create community'}</button>
	</form>
</div>

<style>
	.forms {
		display: grid;
		grid-template-columns: repeat(auto-fit, minmax(280px, 1fr));
		gap: 16px;
		align-items: start;
	}

	h3 {
		margin: 0;
	}

	.code {
		text-transform: uppercase;
		letter-spacing: 0.1em;
		font-family: ui-monospace, 'Cascadia Code', Consolas, monospace;
	}

	.radio {
		display: flex;
		align-items: center;
		gap: 8px;
		margin: 4px 0;
	}
</style>
