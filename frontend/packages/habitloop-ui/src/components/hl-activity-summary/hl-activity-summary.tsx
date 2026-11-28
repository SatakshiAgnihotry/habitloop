import { Component, Prop, h } from '@stencil/core';
import type { ActivityOverview } from '../../types';
import { formatNumber } from '../../utils/chart';

@Component({
  tag: 'hl-activity-summary',
  styleUrl: 'hl-activity-summary.css',
  shadow: true,
})
export class HlActivitySummary {
  @Prop() summary?: ActivityOverview;
  @Prop() heading: string = 'Last 30 days';

  render() {
    const s = this.summary;
    return (
      <section class="summary" aria-label={this.heading || 'Activity summary'}>
        {this.heading && <h3>{this.heading}</h3>}
        {!s ? (
          <p class="muted loading">Loading…</p>
        ) : (
          <div class="tiles">
            <div class="tile completion">
              <span class="value">{formatNumber(s.completionPct30d)}%</span>
              <span class="label">completed</span>
              <div class="meter" role="meter" aria-label="Completion" aria-valuemin={0} aria-valuemax={100} aria-valuenow={s.completionPct30d}>
                <div class="fill" style={{ width: `${Math.max(0, Math.min(100, s.completionPct30d))}%` }}></div>
              </div>
            </div>
            <div class="tile done">
              <span class="value">
                {s.doneLast30d}
                <span class="of"> / {s.scheduledLast30d}</span>
              </span>
              <span class="label">done / planned</span>
            </div>
            <div class="tile streak">
              <span class="value">
                {s.bestCurrentStreak > 0 ? '🔥 ' : ''}
                {s.bestCurrentStreak}
              </span>
              <span class="label">best current streak</span>
            </div>
            <div class="tile habits">
              <span class="value">{s.activeHabits}</span>
              <span class="label">{s.activeHabits === 1 ? 'active habit' : 'active habits'}</span>
            </div>
          </div>
        )}
      </section>
    );
  }
}
