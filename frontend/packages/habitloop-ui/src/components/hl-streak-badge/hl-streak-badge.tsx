import { Component, Prop, h } from '@stencil/core';

@Component({
  tag: 'hl-streak-badge',
  styleUrl: 'hl-streak-badge.css',
  shadow: true,
})
export class HlStreakBadge {
  @Prop() current: number = 0;
  @Prop() longest?: number;
  @Prop() unit: 'days' | 'weeks' = 'days';
  @Prop() showLongest: boolean = false;

  private unitWord(n: number): string {
    if (this.unit === 'weeks') return n === 1 ? 'week' : 'weeks';
    return n === 1 ? 'day' : 'days';
  }

  render() {
    const current = Math.max(0, this.current ?? 0);
    const hasLongest = this.longest !== undefined && this.longest !== null;
    const label =
      `Current streak ${current} ${this.unitWord(current)}` + (hasLongest ? `, longest ${this.longest} ${this.unitWord(this.longest!)}` : '');

    return (
      <span class={{ badge: true, hot: current > 0 }} role="img" aria-label={label} title={label}>
        <span class="flame" aria-hidden="true">
          {current > 0 ? '🔥' : '○'}
        </span>
        <span class="count">{current}</span>
        <span class="unit">{this.unitWord(current)}</span>
        {this.showLongest && hasLongest && <span class="best">best {this.longest}</span>}
      </span>
    );
  }
}
