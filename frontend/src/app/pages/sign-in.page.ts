import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { Session } from '../core/session';

@Component({
  selector: 'app-sign-in',
  imports: [ReactiveFormsModule],
  template: `
    <main class="shell narrow">
      <header class="masthead">
        <p class="eyebrow">Trip War Room</p>
        <h1>Plan a trip together, on one live board.</h1>
        <p class="lede">Sign in to open a room, invite the group, and let the concierge answer inside your budget.</p>
      </header>

      <section class="card">
        <div class="tabs" role="tablist">
          <button type="button" role="tab" [attr.aria-selected]="mode() === 'sign-in'" (click)="mode.set('sign-in')">Sign in</button>
          <button type="button" role="tab" [attr.aria-selected]="mode() === 'register'" (click)="mode.set('register')">Create account</button>
        </div>

        <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
          @if (mode() === 'register') {
            <label for="name">Your name</label>
            <input id="name" formControlName="displayName" autocomplete="name" />
          }

          <label for="email">Email</label>
          <input id="email" type="email" formControlName="email" autocomplete="email" />

          <label for="password">Password</label>
          <input id="password" type="password" formControlName="password" autocomplete="current-password" />
          <p class="hint">At least 8 characters, with a letter and a digit.</p>

          @if (error()) {
            <p class="error" role="alert">{{ error() }}</p>
          }

          <button class="primary" type="submit" [disabled]="busy()">
            {{ busy() ? 'Working...' : mode() === 'register' ? 'Create account' : 'Sign in' }}
          </button>
        </form>
      </section>
    </main>
  `
})
export class SignInPage {
  private readonly session = inject(Session);
  private readonly router = inject(Router);
  private readonly builder = inject(FormBuilder);

  readonly mode = signal<'sign-in' | 'register'>('sign-in');
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);

  readonly form = this.builder.nonNullable.group({
    displayName: ['', [Validators.required, Validators.minLength(2)]],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(8)]]
  });

  submit(): void {
    this.error.set(null);
    const { displayName, email, password } = this.form.getRawValue();

    if (this.mode() === 'register' && this.form.controls.displayName.invalid) {
      this.error.set('Add your name so the group knows who pinned what.');
      return;
    }
    if (this.form.controls.email.invalid || this.form.controls.password.invalid) {
      this.error.set('Enter a valid email and a password of at least 8 characters.');
      return;
    }

    this.busy.set(true);
    const request = this.mode() === 'register'
      ? this.session.register(email, displayName, password)
      : this.session.login(email, password);

    request.subscribe({
      next: () => {
        this.busy.set(false);
        void this.router.navigate(['/trips']);
      },
      error: (failure: Error) => {
        this.busy.set(false);
        this.error.set(failure.message);
      }
    });
  }
}
