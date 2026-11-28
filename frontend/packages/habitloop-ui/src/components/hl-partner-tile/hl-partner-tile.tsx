import { Component, Event, EventEmitter, Prop, h } from '@stencil/core';
import type { PartnerConnection, PartnerProvider } from '../../types';
import { formatDateTime } from '../../utils/dates';

@Component({
  tag: 'hl-partner-tile',
  styleUrl: 'hl-partner-tile.css',
  shadow: true,
})
export class HlPartnerTile {
  @Prop() provider?: PartnerProvider;
  @Prop() connection?: PartnerConnection | null;
  @Prop() timezone?: string;
  @Prop() busy: boolean = false;

  @Event() partnerconnect!: EventEmitter<string>;
  @Event() partnerdisconnect!: EventEmitter<string>;

  render() {
    const p = this.provider;
    if (!p) return null;
    const c = this.connection && this.connection.status === 'Connected' ? this.connection : null;

    return (
      <article class={{ card: true, tile: true, connected: !!c }} aria-label={p.name}>
        <div class="head">
          <span class="icon" aria-hidden="true">
            ⌚
          </span>
          <div class="name">
            <h3>{p.name}</h3>
            <p class="muted">{p.description}</p>
          </div>
          <span class={{ chip: true, good: !!c, status: true }}>{c ? 'Connected' : 'Not connected'}</span>
        </div>

        <div class="types" aria-label="Activity types">
          {p.activityTypes.map(t => (
            <span class="chip">{t}</span>
          ))}
        </div>

        {c && (
          <dl class="details">
            <div>
              <dt>Partner user</dt>
              <dd class="external-id">{c.externalUserId}</dd>
            </div>
            <div>
              <dt>Connected</dt>
              <dd>{formatDateTime(c.connectedAt, this.timezone)}</dd>
            </div>
            <div>
              <dt>Last event</dt>
              <dd>{c.lastEventAt ? formatDateTime(c.lastEventAt, this.timezone) : 'None yet'}</dd>
            </div>
          </dl>
        )}

        <div class="actions">
          {c ? (
            <button class="btn danger disconnect" disabled={this.busy} onClick={() => this.partnerdisconnect.emit(c.id)}>
              Disconnect
            </button>
          ) : (
            <button class="btn connect" disabled={this.busy} onClick={() => this.partnerconnect.emit(p.key)}>
              Connect {p.name}
            </button>
          )}
        </div>

        {c && (
          <div class="extra">
            <slot></slot>
          </div>
        )}
      </article>
    );
  }
}
