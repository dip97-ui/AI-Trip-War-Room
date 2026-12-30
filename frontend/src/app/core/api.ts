import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';
import {
  AuthResponse,
  BoardSnapshot,
  ChatMessage,
  ConciergeAnswer,
  DestinationCatalogueEntry,
  Trip,
  Venue
} from './models';

/** A single place that knows the API's shape and turns a failed response into a readable message. */
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1';

  register(body: { email: string; displayName: string; password: string; role: string }): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.base}/auth/register`, body).pipe(catchError(describe));
  }

  login(body: { email: string; password: string }): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.base}/auth/login`, body).pipe(catchError(describe));
  }

  trips(): Observable<Trip[]> {
    return this.http.get<Trip[]>(`${this.base}/trips`).pipe(catchError(describe));
  }

  trip(tripId: string): Observable<Trip> {
    return this.http.get<Trip>(`${this.base}/trips/${tripId}`).pipe(catchError(describe));
  }

  createTrip(body: { destination: string; startDate: string; endDate: string; totalBudget: number; maxParticipants: number }): Observable<Trip> {
    return this.http.post<Trip>(`${this.base}/trips`, body).pipe(catchError(describe));
  }

  joinTrip(body: { inviteCode: string; role: string }): Observable<Trip> {
    return this.http.post<Trip>(`${this.base}/trips/join`, body).pipe(catchError(describe));
  }

  board(tripId: string): Observable<BoardSnapshot> {
    return this.http.get<BoardSnapshot>(`${this.base}/trips/${tripId}/board`).pipe(catchError(describe));
  }

  /** Destinations that already have a venue dataset, so the room form can offer a picker. */
  catalogue(): Observable<{ destinations: DestinationCatalogueEntry[] }> {
    return this.http.get<{ destinations: DestinationCatalogueEntry[] }>(
      `${this.base}/destinations/catalogue`).pipe(catchError(describe));
  }

  venues(destination: string): Observable<{ destination: string; count: number; venues: Venue[] }> {
    return this.http.get<{ destination: string; count: number; venues: Venue[] }>(
      `${this.base}/destinations/${encodeURIComponent(destination)}/venues`).pipe(catchError(describe));
  }

  pin(tripId: string, body: { venueId: string; dayIndex: number; startTime: string; endTime: string }): Observable<unknown> {
    return this.http.post(`${this.base}/trips/${tripId}/items`, body).pipe(catchError(describe));
  }

  move(tripId: string, itemId: string, body: { dayIndex: number; startTime: string; endTime: string; positionVersion: number }): Observable<unknown> {
    return this.http.patch(`${this.base}/trips/${tripId}/items/${itemId}`, body).pipe(catchError(describe));
  }

  lock(tripId: string, itemId: string): Observable<unknown> {
    return this.http.post(`${this.base}/trips/${tripId}/items/${itemId}/lock`, {}).pipe(catchError(describe));
  }

  unlock(tripId: string, itemId: string): Observable<unknown> {
    return this.http.post(`${this.base}/trips/${tripId}/items/${itemId}/unlock`, {}).pipe(catchError(describe));
  }

  remove(tripId: string, itemId: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/trips/${tripId}/items/${itemId}`).pipe(catchError(describe));
  }

  chat(tripId: string): Observable<ChatMessage[]> {
    return this.http.get<ChatMessage[]>(`${this.base}/trips/${tripId}/chat`).pipe(catchError(describe));
  }

  ask(tripId: string, question: string, anchorItemId: string | null): Observable<ConciergeAnswer> {
    return this.http.post<ConciergeAnswer>(`${this.base}/trips/${tripId}/ai/ask`, { question, anchorItemId }).pipe(catchError(describe));
  }

  openVote(tripId: string, body: { dayIndex: number; slotStart: string; candidateItemIds: string[]; closesInSeconds: number }): Observable<unknown> {
    return this.http.post(`${this.base}/trips/${tripId}/votes`, body).pipe(catchError(describe));
  }

  castBallot(tripId: string, voteId: string, choiceItemId: string): Observable<unknown> {
    return this.http.post(`${this.base}/trips/${tripId}/votes/${voteId}/ballot`, { choiceItemId }).pipe(catchError(describe));
  }

  resolveVote(tripId: string, voteId: string): Observable<unknown> {
    return this.http.post(`${this.base}/trips/${tripId}/votes/${voteId}/resolve`, {}).pipe(catchError(describe));
  }
}

function describe(error: HttpErrorResponse) {
  const detail = error.error?.detail ?? error.message ?? 'The request failed.';
  return throwError(() => new Error(detail));
}
