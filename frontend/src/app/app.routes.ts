import { Routes } from '@angular/router';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { Session } from './core/session';

const signedIn = () => {
  const session = inject(Session);
  const router = inject(Router);
  return session.signedIn() ? true : router.createUrlTree(['/sign-in']);
};

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'trips' },
  { path: 'sign-in', loadComponent: () => import('./pages/sign-in.page').then((m) => m.SignInPage) },
  { path: 'trips', canActivate: [signedIn], loadComponent: () => import('./pages/trips.page').then((m) => m.TripsPage) },
  { path: 'trips/:tripId', canActivate: [signedIn], loadComponent: () => import('./pages/board.page').then((m) => m.BoardPage) },
  { path: '**', redirectTo: 'trips' }
];
