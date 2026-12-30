import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { Session } from '../core/session';
import { Trip } from '../core/models';

@Component({
  selector: 'app-trips',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <main class="shell">
      <header class="bar">
        <div>
          <p class="eyebrow">Trip War Room</p>
          <h1>Your rooms</h1>
        </div>
        <div class="bar-actions">
          <span class="who">{{ session.user()?.displayName }}</span>
          <button type="button" class="ghost" (click)="session.signOut()">Sign out</button>
        </div>
      </header>

      <div class="columns">
        <section class="card">
          <h2>Open a room</h2>
          <form [formGroup]="createForm" (ngSubmit)="create()" novalidate>
            <label for="destination">Destination</label>
            <input id="destination" formControlName="destination" placeholder="Lisbon, Portugal" />
            <p class="hint">Only destinations with a loaded venue dataset can be planned.</p>

            <div class="pair">
              <div>
                <label for="startDate">Start</label>
                <input id="startDate" type="date" formControlName="startDate" />
              </div>
              <div>
                <label for="endDate">End</label>
                <input id="endDate" type="date" formControlName="endDate" />
              </div>
            </div>

            <div class="pair">
              <div>
                <label for="totalBudget">Group budget</label>
                <input id="totalBudget" type="number" min="1" formControlName="totalBudget" />
              </div>
              <div>
                <label for="maxParticipants">Planners</label>
                <input id="maxParticipants" type="number" min="2" max="50" formControlName="maxParticipants" />
              </div>
            </div>

            @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

            <button class="primary" type="submit" [disabled]="busy()">{{ busy() ? 'Opening...' : 'Open room' }}</button>
          </form>
        </section>

        <section class="card">
          <h2>Join with a code</h2>
          <form [formGroup]="joinForm" (ngSubmit)="join()" novalidate>
            <label for="inviteCode">Invite code</label>
            <input id="inviteCode" formControlName="inviteCode" placeholder="AB-7Q2K" autocapitalize="characters" />
            <button class="secondary" type="submit" [disabled]="busy()">Join room</button>
          </form>

          <h2 class="spaced">Active</h2>
          @if (loading()) {
            <p class="muted">Loading your rooms...</p>
          } @else if (trips().length === 0) {
            <p class="muted">No rooms yet. Open one on the left, or join with a code.</p>
          } @else {
            <ul class="rooms">
              @for (trip of trips(); track trip.tripId) {
                <li>
                  <a [routerLink]="['/trips', trip.tripId]">
                    <strong>{{ trip.destination }}</strong>
                    <span class="muted">{{ trip.startDate }} to {{ trip.endDate }} &middot; {{ trip.participants.length }} travellers &middot; {{ trip.totalBudget }} budget</span>
                  </a>
                  <code>{{ trip.inviteCode }}</code>
                </li>
              }
            </ul>
          }
        </section>
      </div>
    </main>
  `
})
export class TripsPage {
  private readonly api = inject(Api);
  private readonly builder = inject(FormBuilder);
  private readonly router = inject(Router);
  protected readonly session = inject(Session);

  readonly trips = signal<Trip[]>([]);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);

  readonly createForm = this.builder.nonNullable.group({
    destination: ['Lisbon, Portugal', Validators.required],
    startDate: ['2027-03-01', Validators.required],
    endDate: ['2027-03-04', Validators.required],
    totalBudget: [500, [Validators.required, Validators.min(1)]],
    maxParticipants: [6, [Validators.required, Validators.min(2), Validators.max(50)]]
  });

  readonly joinForm = this.builder.nonNullable.group({
    inviteCode: ['', Validators.required]
  });

  constructor() {
    this.reload();
  }

  reload(): void {
    this.loading.set(true);
    this.api.trips().subscribe({
      next: (trips) => {
        this.trips.set(trips);
        this.loading.set(false);
      },
      error: (failure: Error) => {
        this.error.set(failure.message);
        this.loading.set(false);
      }
    });
  }

  create(): void {
    if (this.createForm.invalid) {
      this.error.set('Fill in the destination, dates and a budget of at least 1.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    this.api.createTrip(this.createForm.getRawValue()).subscribe({
      next: (trip) => {
        this.busy.set(false);
        void this.router.navigate(['/trips', trip.tripId]);
      },
      error: (failure: Error) => {
        this.busy.set(false);
        this.error.set(failure.message);
      }
    });
  }

  join(): void {
    if (this.joinForm.invalid) {
      this.error.set('Enter the invite code the leader shared.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    this.api.joinTrip({ inviteCode: this.joinForm.getRawValue().inviteCode.trim().toUpperCase(), role: 'Planner' }).subscribe({
      next: (trip) => {
        this.busy.set(false);
        void this.router.navigate(['/trips', trip.tripId]);
      },
      error: (failure: Error) => {
        this.busy.set(false);
        this.error.set(failure.message);
      }
    });
  }
}
