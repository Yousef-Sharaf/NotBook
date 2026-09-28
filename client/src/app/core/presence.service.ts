import { Injectable, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { PresenceCountsDto } from './models';
import { getVisitorId } from './visitor-id';

@Injectable({ providedIn: 'root' })
export class PresenceService {
  readonly online = signal(0);
  readonly inSession = signal(0);

  private connection: signalR.HubConnection | null = null;

  start(): void {
    if (this.connection) return;

    const visitorId = getVisitorId();
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(`/hubs/presence?visitorId=${visitorId}`)
      .withAutomaticReconnect()
      .build();

    connection.on('CountsUpdated', (counts: PresenceCountsDto) => {
      this.online.set(counts.online);
      this.inSession.set(counts.inSession);
    });

    this.connection = connection;

    connection.start().catch(() => {
      // Presence is a dashboard nicety; a failed connection just leaves the
      // counters at 0 instead of breaking the rest of the app.
    });
  }
}
