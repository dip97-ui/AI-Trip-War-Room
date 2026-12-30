import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { Api } from './api';
import { AuthResponse, User } from './models';

const TOKEN_KEY = 'twr.token';
const USER_KEY = 'twr.user';

/** Holds the signed-in traveller. The token lives in localStorage so a refresh keeps the session. */
@Injectable({ providedIn: 'root' })
export class Session {
  private readonly api = inject(Api);
  private readonly router = inject(Router);

  private readonly tokenSignal = signal<string | null>(localStorage.getItem(TOKEN_KEY));
  private readonly userSignal = signal<User | null>(readUser());

  readonly token = this.tokenSignal.asReadonly();
  readonly user = this.userSignal.asReadonly();
  readonly signedIn = computed(() => this.tokenSignal() !== null);

  login(email: string, password: string): Observable<AuthResponse> {
    return this.api.login({ email, password }).pipe(tap((auth) => this.apply(auth)));
  }

  register(email: string, displayName: string, password: string): Observable<AuthResponse> {
    return this.api.register({ email, displayName, password, role: 'Planner' }).pipe(tap((auth) => this.apply(auth)));
  }

  signOut(): void {
    localStorage.removeItem(TOKEN_KEY);
    localStorage.removeItem(USER_KEY);
    this.tokenSignal.set(null);
    this.userSignal.set(null);
    void this.router.navigate(['/sign-in']);
  }

  private apply(auth: AuthResponse): void {
    localStorage.setItem(TOKEN_KEY, auth.accessToken);
    localStorage.setItem(USER_KEY, JSON.stringify(auth.user));
    this.tokenSignal.set(auth.accessToken);
    this.userSignal.set(auth.user);
  }
}

function readUser(): User | null {
  const raw = localStorage.getItem(USER_KEY);
  if (!raw) return null;
  try {
    return JSON.parse(raw) as User;
  } catch {
    return null;
  }
}
