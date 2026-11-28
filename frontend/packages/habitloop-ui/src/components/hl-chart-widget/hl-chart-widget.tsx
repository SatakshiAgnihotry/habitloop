import { Component, Prop, h } from '@stencil/core';
import type { ChartPoint } from '../../types';
import { barGeometry, formatNumber, labelStep, showLabel } from '../../utils/chart';

const SLOT = 10; // SVG units per point
const STATUS_TEXT: Record<string, string> = { Done: 'Done', Missed: 'Missed', NotScheduled: 'Not planned' };

@Component({
  tag: 'hl-chart-widget',
  styleUrl: 'hl-chart-widget.css',
  shadow: true,
})
export class HlChartWidget {
  @Prop() heading: string = '';
  @Prop() type: 'bar' | 'strip' = 'bar';
  @Prop() points: ChartPoint[] = [];
  @Prop() max?: number;
  @Prop() unit: string = '';
  @Prop() height: number = 140;
  @Prop() maxLabels: number = 8;
  @Prop() valueLabel: string = 'Done';
  @Prop() targetLabel: string = 'Planned';
  @Prop() emptyText: string = 'No data yet';

  private titleOf(p: ChartPoint): string {
    if (p.title) return p.title;
    if (this.type === 'strip') return `${p.label}: ${STATUS_TEXT[p.status ?? 'NotScheduled']}`;
    const target = p.target !== undefined ? ` of ${formatNumber(p.target)}` : '';
    return `${p.label}: ${formatNumber(p.value)}${target}${this.unit}`;
  }

  private renderLabels(points: ChartPoint[]) {
    const step = labelStep(points.length, this.maxLabels);
    return (
      <div class="labels" aria-hidden="true">
        {points.map((p, i) => (
          <span>{showLabel(i, points.length, step) ? p.label : ''}</span>
        ))}
      </div>
    );
  }

  private renderBars(points: ChartPoint[]) {
    const { top, bars } = barGeometry(points, this.max);
    const hasTargets = points.some(p => p.target !== undefined);
    const width = points.length * SLOT;
    return [
      <div class="plot" style={{ height: `${this.height}px` }}>
        <span class="axis-top" aria-hidden="true">
          {formatNumber(top)}
          {this.unit}
        </span>
        <svg viewBox={`0 0 ${width} 100`} preserveAspectRatio="none" role="presentation">
          <line class="baseline" x1="0" y1="100" x2={width} y2="100" />
          {points.map((p, i) => (
            <g class="slot">
              <title>{this.titleOf(p)}</title>
              {/* full-height transparent rect so the tooltip works on empty slots too */}
              <rect class="hit" x={i * SLOT} y="0" width={SLOT} height="100" />
              {p.target !== undefined && <rect class="target" x={i * SLOT + 1.5} y={100 - bars[i].targetPct} width={SLOT - 3} height={bars[i].targetPct} />}
              <rect class="value" x={i * SLOT + 1.5} y={100 - bars[i].valuePct} width={SLOT - 3} height={bars[i].valuePct} />
            </g>
          ))}
        </svg>
      </div>,
      this.renderLabels(points),
      hasTargets && (
        <div class="legend" aria-hidden="true">
          <span>
            <i class="swatch value"></i>
            {this.valueLabel}
          </span>
          <span>
            <i class="swatch target"></i>
            {this.targetLabel}
          </span>
        </div>
      ),
    ];
  }

  private renderStrip(points: ChartPoint[]) {
    const width = points.length * SLOT;
    return [
      <svg class="strip" viewBox={`0 0 ${width} ${SLOT}`} preserveAspectRatio="xMinYMid meet" role="presentation">
        {points.map((p, i) => (
          <rect class={`day ${p.status ?? 'NotScheduled'}`} x={i * SLOT + 1} y="1" width={SLOT - 2} height={SLOT - 2} rx="1.5">
            <title>{this.titleOf(p)}</title>
          </rect>
        ))}
      </svg>,
      this.renderLabels(points),
      <div class="legend" aria-hidden="true">
        <span>
          <i class="swatch Done"></i>Done
        </span>
        <span>
          <i class="swatch Missed"></i>Missed
        </span>
        <span>
          <i class="swatch NotScheduled"></i>Not planned
        </span>
      </div>,
    ];
  }

  render() {
    const points = this.points ?? [];
    return (
      <figure class="chart">
        {this.heading && <figcaption>{this.heading}</figcaption>}
        {points.length === 0 ? <p class="empty muted">{this.emptyText}</p> : this.type === 'strip' ? this.renderStrip(points) : this.renderBars(points)}
        {points.length > 0 && (
          <table class="sr-only">
            <caption>{this.heading}</caption>
            <tbody>
              {points.map(p => (
                <tr>
                  <td>{this.titleOf(p)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </figure>
    );
  }
}
