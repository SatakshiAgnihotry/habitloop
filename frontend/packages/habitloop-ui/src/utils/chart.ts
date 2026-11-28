import type { ChartPoint } from '../types';

export function niceMax(value: number): number {
  if (!Number.isFinite(value) || value <= 0) return 1;
  const power = Math.pow(10, Math.floor(Math.log10(value)));
  for (const step of [1, 2, 2.5, 5, 10]) {
    if (value <= step * power) return step * power;
  }
  return 10 * power;
}

export interface BarGeometry {
  valuePct: number;
  targetPct: number;
}

export function barGeometry(points: readonly ChartPoint[], max?: number): { top: number; bars: BarGeometry[] } {
  const biggest = points.reduce((m, p) => Math.max(m, p.value ?? 0, p.target ?? 0), 0);
  const top = max && max > 0 ? max : niceMax(biggest);
  const pct = (v: number | undefined) => Math.max(0, Math.min(100, ((v ?? 0) / top) * 100));
  return { top, bars: points.map(p => ({ valuePct: pct(p.value), targetPct: pct(p.target) })) };
}

export function labelStep(count: number, maxLabels: number): number {
  if (count <= maxLabels || maxLabels <= 0) return 1;
  return Math.ceil(count / maxLabels);
}

export function showLabel(index: number, count: number, step: number): boolean {
  return step === 1 || index === count - 1 || (index % step === 0 && count - 1 - index >= step / 2);
}

export function formatNumber(value: number | undefined): string {
  if (value === undefined || !Number.isFinite(value)) return '0';
  return Number.isInteger(value) ? String(value) : value.toFixed(1);
}
