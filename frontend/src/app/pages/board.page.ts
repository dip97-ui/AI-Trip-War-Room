import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { BoardFrame, BoardSocket } from '../core/board-socket';
import { Session } from '../core/session';
import { BoardSnapshot, ChatMessage, ConciergeAnswer, Trip, Venue } from '../core/models';

@Component({
  selector: 'app-board',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <main class="shell wide">
      @if (trip(); as room) {
        <header class="bar">
          <div>
            <p class="eyebrow"><a routerLink="/trips">Rooms</a> / {{ room.destination }}</p>
            <h1>{{ room.destination }}</h1>
            <p class="muted">{{ room.startDate }} to {{ room.endDate }} &middot; invite code <code>{{ room.inviteCode }}</code></p>
          </div>
          <div class="bar-actions">
            <span class="pill" [class.live]="socket.connected()">{{ socket.connected() ? 'Live' : 'Reconnecting' }}</span>
            <span class="who">{{ session.user()?.displayName }}</span>
          </div>
        </header>

        @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
        @if (socket.lastError(); as socketError) { <p class="error" role="alert">{{ socketError }}</p> }

        <div class="board-layout">
          <section class="board">
            @for (day of days(); track day.index) {
              <article class="day">
                <h2>Day {{ day.index + 1 }}</h2>
                <p class="muted small">{{ day.label }}</p>

                @if (itemsFor(day.index).length === 0) {
                  <p class="empty">Nothing pinned yet.</p>
                }

                @for (item of itemsFor(day.index); track item.itemId) {
                  <div class="item" [class.locked]="item.lifecycleStage === 'Locked'" [class.voting]="item.lifecycleStage === 'Voting'">
                    <div class="item-head">
                      <strong>{{ item.venueName }}</strong>
                      <span class="price">{{ item.pricePerPerson }}</span>
                    </div>
                    <p class="muted small">{{ item.startTime }} to {{ item.endTime }} &middot; {{ item.category }} &middot; {{ item.lifecycleStage }}</p>

                    <div class="item-actions">
                      @if (item.lifecycleStage !== 'Locked') {
                        <button type="button" class="ghost" (click)="move(item.itemId, item.dayIndex + 1, item.startTime, item.endTime, item.positionVersion)" [disabled]="item.dayIndex + 1 >= room.dayCount">Next day</button>
                      }
                      @if (item.lifecycleStage === 'Locked') {
                        <button type="button" class="ghost" (click)="unlock(item.itemId)">Unlock</button>
                      } @else {
                        <button type="button" class="ghost" (click)="lock(item.itemId)">Lock</button>
                        <button type="button" class="ghost danger" (click)="remove(item.itemId)">Remove</button>
                      }
                    </div>
                  </div>
                }
              </article>
            }
          </section>

          <aside class="rail">
            <section class="card">
              <h2>Budget</h2>
              @if (snapshot(); as board) {
                <p class="figure">{{ board.budget.plannedTotal }} <span class="muted">of {{ board.budget.totalBudget }}</span></p>
                <p class="muted small">{{ board.budget.remaining }} left{{ board.budget.overBudget ? ' - over budget' : '' }}</p>
                <ul class="split">
                  @for (share of board.budget.perPerson; track share.userId) {
                    <li [class.over]="share.overCeiling">
                      <span>{{ share.displayName }}</span>
                      <span>{{ share.total }}</span>
                    </li>
                  }
                </ul>
              }
            </section>

            @if (conflicts().length > 0) {
              <section class="card">
                <h2>Conflicts</h2>
                <ul class="conflicts">
                  @for (conflict of conflicts(); track conflict.details) {
                    <li>
                      <span class="pill">{{ conflict.type }}</span>
                      <span class="muted small">{{ conflict.details }}</span>
                    </li>
                  }
                </ul>
              </section>
            }

            <section class="card">
              <h2>Votes</h2>
              @if (openVotes().length === 0) {
                <p class="muted small">No vote is open. Pin two options on the same day, then open a vote.</p>
              }

              @for (vote of openVotes(); track vote.voteId) {
                <div class="vote">
                  <p class="muted small">Day {{ vote.dayIndex + 1 }} from {{ vote.slotStart }} - closes {{ clock(vote.closesAt) }}</p>
                  <ul class="split">
                    @for (candidate of vote.candidateItemIds; track candidate) {
                      <li>
                        <span>{{ itemName(candidate) }}</span>
                        <span>{{ vote.tally[candidate] || 0 }}</span>
                      </li>
                    }
                  </ul>
                  <div class="vote-actions">
                    @for (candidate of vote.candidateItemIds; track candidate) {
                      <button type="button" class="ghost" (click)="castBallot(vote.voteId, candidate)" [disabled]="busy()">
                        Vote {{ itemName(candidate) }}
                      </button>
                    }
                  </div>
                  @if (isLeader()) {
                    <button type="button" class="secondary" (click)="resolveVote(vote.voteId)" [disabled]="busy()">Close vote</button>
                  }
                </div>
              }

              @if (voteDay() !== null) {
                <button type="button" class="secondary" (click)="openVote(voteDay()!)" [disabled]="busy()">
                  Open a vote for day {{ voteDay()! + 1 }}
                </button>
              }
            </section>

            <section class="card">
              <h2>Pin a venue</h2>
              <form [formGroup]="pinForm" (ngSubmit)="pin()" novalidate>
                <label for="venue">Venue</label>
                <select id="venue" formControlName="venueId">
                  <option value="" disabled>Choose a venue</option>
                  @for (venue of venues(); track venue.venueId) {
                    <option [value]="venue.venueId">{{ venue.name }} - {{ venue.pricePerPerson }} - {{ venue.category }}</option>
                  }
                </select>

                <div class="pair">
                  <div>
                    <label for="day">Day</label>
                    <select id="day" formControlName="dayIndex">
                      @for (day of days(); track day.index) {
                        <option [value]="day.index">{{ day.index + 1 }}</option>
                      }
                    </select>
                  </div>
                  <div>
                    <label for="start">Start</label>
                    <input id="start" type="time" formControlName="startTime" />
                  </div>
                </div>

                <button class="primary" type="submit" [disabled]="busy()">Pin to board</button>
              </form>
            </section>

            <section class="card">
              <h2>Concierge</h2>
              <form [formGroup]="askForm" (ngSubmit)="ask()" novalidate>
                <label for="question">Ask inside your constraints</label>
                <textarea id="question" rows="3" formControlName="question"></textarea>
                <button class="secondary" type="submit" [disabled]="asking()">{{ asking() ? 'Thinking...' : 'Ask' }}</button>
              </form>

              @if (answer(); as reply) {
                <div class="answer">
                  <p>{{ reply.answer }}</p>
                  <p class="muted small">Grounded in {{ reply.sourceEvents.length }} venue record(s).</p>
                  @if (reply.candidates.length > 0) {
                    <ul class="split">
                      @for (candidate of reply.candidates; track candidate.venueId) {
                        <li><span>{{ candidate.name }}</span><span>{{ candidate.pricePerPerson }}</span></li>
                      }
                    </ul>
                  }
                </div>
              }
            </section>

            <section class="card">
              <h2>Room chat</h2>
              <ul class="chat">
                @for (message of messages(); track message.messageId) {
                  <li [class.ai]="message.type === 'AiAnswer'" [class.system]="message.type !== 'Chat' && message.type !== 'AiAnswer'">
                    <span class="muted small">{{ message.type }}</span>
                    <p>{{ message.body }}</p>
                  </li>
                }
              </ul>
              <form [formGroup]="chatForm" (ngSubmit)="send()" novalidate>
                <label class="visually-hidden" for="chatBody">Message</label>
                <input id="chatBody" formControlName="body" placeholder="Say something to the room" />
                <button class="ghost" type="submit">Send</button>
              </form>
            </section>
          </aside>
        </div>
      } @else {
        <p class="muted">Loading the room...</p>
      }
    </main>
  `
})
export class BoardPage {
  private readonly api = inject(Api);
  private readonly route = inject(ActivatedRoute);
  private readonly builder = inject(FormBuilder);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly session = inject(Session);
  protected readonly socket = inject(BoardSocket);

  readonly trip = signal<Trip | null>(null);
  readonly snapshot = signal<BoardSnapshot | null>(null);
  readonly venues = signal<Venue[]>([]);
  readonly messages = signal<ChatMessage[]>([]);
  readonly answer = signal<ConciergeAnswer | null>(null);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly asking = signal(false);

  readonly conflicts = computed(() => this.snapshot()?.conflicts ?? []);

  readonly openVotes = computed(() => (this.snapshot()?.votes ?? []).filter((vote) => vote.status === 'Open'));

  readonly isLeader = computed(() => {
    const room = this.trip();
    const me = this.session.user();
    return !!room && !!me && room.leaderUserId === me.id;
  });

  /** The first day that has at least two pinned options, so a vote has something to contest. */
  readonly voteDay = computed(() => {
    const items = this.snapshot()?.items ?? [];
    const contested = this.days().find((day) => items.filter((item) => item.dayIndex === day.index).length >= 2);
    return contested ? contested.index : null;
  });

  readonly days = computed(() => {
    const room = this.trip();
    if (!room) return [];
    return Array.from({ length: room.dayCount }, (_, index) => ({
      index,
      label: new Date(new Date(room.startDate).getTime() + index * 86_400_000).toDateString().slice(4)
    }));
  });

  readonly pinForm = this.builder.nonNullable.group({
    venueId: ['', Validators.required],
    dayIndex: [0, Validators.required],
    startTime: ['19:00', Validators.required]
  });

  readonly askForm = this.builder.nonNullable.group({
    question: ['Suggest a vegetarian dinner under 25 per person', Validators.required]
  });

  readonly chatForm = this.builder.nonNullable.group({ body: ['', Validators.required] });

  constructor() {
    const tripId = this.route.snapshot.paramMap.get('tripId');
    if (!tripId) {
      this.error.set('No room was requested.');
      return;
    }

    this.api.trip(tripId).subscribe({
      next: (room) => {
        this.trip.set(room);
        this.api.venues(room.destination).subscribe({
          next: (catalogue) => this.venues.set(catalogue.venues),
          error: (failure: Error) => this.error.set(failure.message)
        });
      },
      error: (failure: Error) => this.error.set(failure.message)
    });

    this.refresh(tripId);
    this.loadChat(tripId);

    const token = this.session.token();
    if (token) {
      this.socket.open(tripId, token);
      this.socket.events$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((frame) => this.onFrame(tripId, frame));
    }
  }

  itemsFor(dayIndex: number) {
    return (this.snapshot()?.items ?? []).filter((item) => item.dayIndex === dayIndex);
  }

  itemName(itemId: string): string {
    return (this.snapshot()?.items ?? []).find((item) => item.itemId === itemId)?.venueName ?? 'Removed option';
  }

  clock(iso: string): string {
    return new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
  }

  openVote(dayIndex: number): void {
    const tripId = this.trip()?.tripId;
    const items = this.itemsFor(dayIndex);
    if (!tripId || items.length < 2) {
      this.error.set('A vote needs at least two options on the same day.');
      return;
    }

    const slotStart = items.map((item) => item.startTime).sort()[0];
    this.busy.set(true);
    this.api.openVote(tripId, {
      dayIndex,
      slotStart,
      candidateItemIds: items.map((item) => item.itemId),
      closesInSeconds: 120
    }).subscribe({
      next: () => {
        this.busy.set(false);
        this.refresh(tripId);
      },
      error: (failure: Error) => {
        this.busy.set(false);
        this.error.set(failure.message);
      }
    });
  }

  castBallot(voteId: string, choiceItemId: string): void {
    const tripId = this.trip()?.tripId;
    if (!tripId) return;

    this.busy.set(true);
    this.api.castBallot(tripId, voteId, choiceItemId).subscribe({
      next: () => {
        this.busy.set(false);
        this.refresh(tripId);
      },
      error: (failure: Error) => {
        this.busy.set(false);
        this.error.set(failure.message);
      }
    });
  }

  resolveVote(voteId: string): void {
    const tripId = this.trip()?.tripId;
    if (!tripId) return;

    this.busy.set(true);
    this.api.resolveVote(tripId, voteId).subscribe({
      next: () => {
        this.busy.set(false);
        this.refresh(tripId);
      },
      error: (failure: Error) => {
        this.busy.set(false);
        this.error.set(failure.message);
      }
    });
  }

  pin(): void {
    const tripId = this.trip()?.tripId;
    if (!tripId || this.pinForm.invalid) {
      this.error.set('Choose a venue and a start time first.');
      return;
    }

    const { venueId, dayIndex, startTime } = this.pinForm.getRawValue();
    const endTime = addHours(startTime, 2);
    this.busy.set(true);
    this.error.set(null);

    this.api.pin(tripId, { venueId, dayIndex: Number(dayIndex), startTime: `${startTime}:00`, endTime: `${endTime}:00` }).subscribe({
      next: () => {
        this.busy.set(false);
        this.refresh(tripId);
      },
      error: (failure: Error) => {
        this.busy.set(false);
        this.error.set(failure.message);
      }
    });
  }

  move(itemId: string, dayIndex: number, startTime: string, endTime: string, positionVersion: number): void {
    const tripId = this.trip()?.tripId;
    if (!tripId) return;

    this.api.move(tripId, itemId, { dayIndex, startTime, endTime, positionVersion }).subscribe({
      next: () => this.refresh(tripId),
      error: (failure: Error) => {
        this.error.set(failure.message);
        this.refresh(tripId);
      }
    });
  }

  lock(itemId: string): void {
    const tripId = this.trip()?.tripId;
    if (!tripId) return;
    this.api.lock(tripId, itemId).subscribe({
      next: () => this.refresh(tripId),
      error: (failure: Error) => this.error.set(failure.message)
    });
  }

  unlock(itemId: string): void {
    const tripId = this.trip()?.tripId;
    if (!tripId) return;
    this.api.unlock(tripId, itemId).subscribe({
      next: () => this.refresh(tripId),
      error: (failure: Error) => this.error.set(failure.message)
    });
  }

  remove(itemId: string): void {
    const tripId = this.trip()?.tripId;
    if (!tripId) return;
    this.api.remove(tripId, itemId).subscribe({
      next: () => this.refresh(tripId),
      error: (failure: Error) => this.error.set(failure.message)
    });
  }

  ask(): void {
    const tripId = this.trip()?.tripId;
    if (!tripId || this.askForm.invalid) return;

    this.asking.set(true);
    this.error.set(null);
    this.api.ask(tripId, this.askForm.getRawValue().question, null).subscribe({
      next: (reply) => {
        this.answer.set(reply);
        this.asking.set(false);
        this.loadChat(tripId);
      },
      error: (failure: Error) => {
        this.asking.set(false);
        this.error.set(failure.message);
      }
    });
  }

  send(): void {
    const tripId = this.trip()?.tripId;
    const body = this.chatForm.getRawValue().body.trim();
    if (!tripId || body.length === 0) return;

    this.socket.send('trip.chat.send', { body });
    this.chatForm.reset({ body: '' });
  }

  private refresh(tripId: string): void {
    this.api.board(tripId).subscribe({
      next: (board) => this.snapshot.set(board),
      error: (failure: Error) => this.error.set(failure.message)
    });
  }

  private loadChat(tripId: string): void {
    this.api.chat(tripId).subscribe({
      next: (messages) => this.messages.set(messages),
      error: (failure: Error) => this.error.set(failure.message)
    });
  }

  private onFrame(tripId: string, frame: BoardFrame): void {
    switch (frame.event) {
      case 'trip.sync.snapshot':
      case 'trip.board.update':
      case 'trip.board.removed':
      case 'trip.budget.update':
      case 'trip.board.conflict':
      case 'trip.vote.resolved':
        this.refresh(tripId);
        break;
      case 'trip.board.rejected':
        this.error.set('Another planner moved that card first. The board has been refreshed to their version.');
        this.refresh(tripId);
        break;
      case 'trip.chat.message':
        this.loadChat(tripId);
        break;
      case 'trip.ai.suggestion':
        this.loadChat(tripId);
        break;
      case 'trip.error':
        this.error.set((frame.payload as { message?: string }).message ?? 'The room rejected that action.');
        break;
    }
  }
}

function addHours(time: string, hours: number): string {
  const [hour, minute] = time.split(':').map(Number);
  const total = (hour + hours) % 24;
  return `${String(total).padStart(2, '0')}:${String(minute).padStart(2, '0')}`;
}
