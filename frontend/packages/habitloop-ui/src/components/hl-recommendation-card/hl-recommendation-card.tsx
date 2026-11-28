import { Component, Event, EventEmitter, Prop, h } from '@stencil/core';
import type { RecommendationCardData, RecommendationType } from '../../types';
import { describeSchedule } from '../../utils/schedule';

const TYPE_INFO: Record<RecommendationType, { icon: string; label: string; accept: string }> = {
  Timing: { icon: '⏰', label: 'Better time', accept: 'Accept' },
  Frequency: { icon: '📅', label: 'Frequency', accept: 'Accept' },
  WeakWeekday: { icon: '🔁', label: 'Swap a day', accept: 'Accept' },
  Challenge: { icon: '🏆', label: 'Challenge you may like', accept: 'Join' },
  Community: { icon: '👥', label: 'Community you may like', accept: 'Join' },
};

@Component({
  tag: 'hl-recommendation-card',
  styleUrl: 'hl-recommendation-card.css',
  shadow: true,
})
export class HlRecommendationCard {
  @Prop() recommendation?: RecommendationCardData;
  @Prop() busy: boolean = false;

  @Event() recommendationaccept!: EventEmitter<string>;
  @Event() recommendationdismiss!: EventEmitter<string>;

  render() {
    const r = this.recommendation;
    if (!r) return null;
    const info = TYPE_INFO[r.type] ?? { icon: '💡', label: r.type, accept: 'Accept' };
    const schedule = r.proposedChange?.schedule;

    return (
      <article class={{ card: true, rec: true, [r.type]: true }} aria-label={r.title}>
        <div class="head">
          <span class="icon" aria-hidden="true">
            {info.icon}
          </span>
          <span class="type">{info.label}</span>
          {r.habitName && <span class="chip habit">{r.habitName}</span>}
        </div>
        <h3>{r.title}</h3>
        <p class="reason">
          <span class="why">Why: </span>
          {r.reason}
        </p>
        {schedule && (
          <p class="change">
            <span class="muted">New plan: </span>
            <strong>{describeSchedule(schedule)}</strong>
          </p>
        )}
        <div class="actions">
          {r.status === 'New' ? (
            [
              <button class="btn accept" disabled={this.busy} onClick={() => this.recommendationaccept.emit(r.id)}>
                {info.accept}
              </button>,
              <button class="btn secondary dismiss" disabled={this.busy} onClick={() => this.recommendationdismiss.emit(r.id)}>
                Dismiss
              </button>,
            ]
          ) : (
            <span class={{ chip: true, good: r.status === 'Accepted', status: true }}>{r.status}</span>
          )}
        </div>
      </article>
    );
  }
}
