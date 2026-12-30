import { Injectable, signal } from '@angular/core';
import { Observable, Subject } from 'rxjs';

export interface BoardFrame<T = unknown> {
  event: string;
  tripId: string;
  payload: T;
  ts: number;
}

/**
 * One socket per open room. It reconnects with a short backoff and re-requests nothing: the server
 * sends a fresh snapshot on connect, which is what makes a dropped connection recoverable.
 */
@Injectable({ providedIn: 'root' })
export class BoardSocket {
  private socket: WebSocket | null = null;
  private frames = new Subject<BoardFrame>();
  private attempt = 0;
  private closedByUs = false;

  readonly connected = signal(false);
  readonly lastError = signal<string | null>(null);

  readonly events$: Observable<BoardFrame> = this.frames.asObservable();

  open(tripId: string, token: string): void {
    this.close();
    this.closedByUs = false;

    const url = `${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws/trips/${tripId}?access_token=${encodeURIComponent(token)}`;
    const socket = new WebSocket(url);
    this.socket = socket;

    socket.onopen = () => {
      this.attempt = 0;
      this.connected.set(true);
      this.lastError.set(null);
    };

    socket.onmessage = (message) => {
      try {
        this.frames.next(JSON.parse(message.data) as BoardFrame);
      } catch {
        this.lastError.set('Received a frame the client could not read.');
      }
    };

    socket.onclose = () => {
      this.connected.set(false);
      if (this.closedByUs) return;

      this.attempt += 1;
      const delay = Math.min(8000, 500 * 2 ** this.attempt);
      setTimeout(() => {
        if (!this.closedByUs && this.socket === socket) this.open(tripId, token);
      }, delay);
    };
  }

  send(event: string, payload: unknown): void {
    if (this.socket?.readyState !== WebSocket.OPEN) {
      this.lastError.set('The live connection is not open yet. Reconnecting.');
      return;
    }
    this.socket.send(JSON.stringify({ event, payload }));
  }

  close(): void {
    this.closedByUs = true;
    this.socket?.close();
    this.socket = null;
    this.connected.set(false);
  }
}
