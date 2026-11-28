import { Component, Event, EventEmitter, Prop, h } from '@stencil/core';
import type { ChallengeCardData } from '../../types';
import { challengePhase, formatDayRange, todayIn } from '../../utils/dates';

const PHASE_TEXT = { upcoming: 'Upcoming', active: 'Active', ended: 'Ended' } as const;
const PHASE_CHIP = { upcoming: 'info', active: 'good', ended: '' } as const;

@Component({
  tag: 'hl-challenge-card',
  styleUrl: 'hl-challenge-card.css',
  shadow: true,
})
export class HlChallengeCard {
  @Prop() challenge?: ChallengeCardData;
  @Prop() today?: string;
  @Prop() busy: boolean = false;

  @Event() challengeselect!: EventEmitter<string>;
  @Event() challengejoin!: EventEmitter<string>;
  @Event() inviteaccept!: EventEmitter<string>;
  @Event() invitedecline!: EventEmitter<string>;

  private stop(e: Event) {
    e.stopPropagation();
  }

  private renderAction(c: ChallengeCardData, ended: boolean) {
    if (c.isParticipant) {
      return <span class="chip good joined">✓ Joined</span>;
    }
    if (c.pendingInviteId) {
      const inviteId = c.pendingInviteId;
      return [
        <span class="chip info">You're invited</span>,
        <button
          class="btn accept"
          disabled={this.busy}
          onClick={e => {
            this.stop(e);
            this.inviteaccept.emit(inviteId);
          }}
        >
          Accept invite
        </button>,
        <button
          class="btn secondary decline"
          disabled={this.busy}
          onClick={e => {
            this.stop(e);
            this.invitedecline.emit(inviteId);
          }}
        >
          Decline
        </button>,
      ];
    }
    if (c.visibility === 'Private') {
      return <span class="chip">🔒 Invite only</span>;
    }
    if (ended) {
      return <span class="chip">Finished</span>;
    }
    return (
      <button
        class="btn join"
        disabled={this.busy}
        onClick={e => {
          this.stop(e);
          this.challengejoin.emit(c.id);
        }}
      >
        Join challenge
      </button>
    );
  }

  render() {
    const c = this.challenge;
    if (!c) return null;
    const phase = challengePhase(c.startDate, c.endDate, this.today ?? todayIn());

    return (
      <article class="card challenge" aria-label={c.name}>
        <div class="tags">
          <span class="chip">{c.category}</span>
          <span class={`chip ${PHASE_CHIP[phase]}`}>{PHASE_TEXT[phase]}</span>
          {c.visibility === 'Private' && <span class="chip">🔒 Private</span>}
        </div>
        <h3>
          <button class="title" onClick={() => this.challengeselect.emit(c.id)}>
            {c.name}
          </button>
        </h3>
        {c.description && <p class="description">{c.description}</p>}
        <dl class="meta">
          <div>
            <dt>Dates</dt>
            <dd>{formatDayRange(c.startDate, c.endDate)}</dd>
          </div>
          <div>
            <dt>Goal</dt>
            <dd>{c.targetDays} days</dd>
          </div>
          <div>
            <dt>People</dt>
            <dd>{c.participantCount}</dd>
          </div>
        </dl>
        <div class="actions">
          {this.renderAction(c, phase === 'ended')}
          <slot></slot>
        </div>
      </article>
    );
  }
}
