import { Injectable, NgZone, OnDestroy, inject } from '@angular/core';
import { HubConnection, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { BehaviorSubject, Observable, Subject, Subscription } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Order } from '../api/erp.api';
import { AuthService } from './auth.service';

/**
 * Real-time order notifications from /hubs/orders.
 *
 * Only Admin and Manager accounts are allowed into the hub's "orders:management"
 * group, so Employees never open a connection. The JWT is read on every
 * (re)connect through accessTokenFactory so a refreshed token is used.
 */
@Injectable({ providedIn: 'root' })
export class OrderRealtimeService implements OnDestroy {
  private readonly auth = inject(AuthService);
  private readonly zone = inject(NgZone);

  private readonly newOrderSubject = new Subject<Order>();
  private readonly connectedSubject = new BehaviorSubject<boolean>(false);
  private readonly authSubscription: Subscription;

  readonly newOrder$: Observable<Order> = this.newOrderSubject.asObservable();
  readonly connected$: Observable<boolean> = this.connectedSubject.asObservable();

  private hub?: HubConnection;

  constructor() {
    // Clear the connection when the session ends (401, logout button, etc.).
    this.authSubscription = this.auth.logout$.subscribe(() => this.stop());
  }

  /** Connects when the current session is an authenticated Admin/Manager. */
  start(): void {
    if (!this.canConnect()) {
      this.stop();
      return;
    }

    if (this.hub) {
      return;
    }

    const hub = this.createHubConnection(() => this.auth.getToken() ?? '');
    this.hub = hub;

    hub.on('NewOrderReceived', (order: Order) => {
      this.zone.run(() => this.newOrderSubject.next(order));
    });

    hub.start()
      .then(() => {
        if (this.hub !== hub) {
          // stop() was called while the handshake was in flight.
          return hub.stop().catch(() => undefined);
        }
        this.connectedSubject.next(true);
        return undefined;
      })
      .catch((error) => {
        if (this.hub === hub) {
          this.hub = undefined;
        }
        this.connectedSubject.next(false);
        // Never log the SignalR error object: its message can include the hub URL
        // with the ?access_token= JWT query string. Keep the console clean in prod.
        console.error('Order realtime connection failed');
      });
  }

  /** Stops and releases the hub connection (safe to call repeatedly). */
  stop(): void {
    const hub = this.hub;
    this.hub = undefined;
    this.connectedSubject.next(false);

    if (!hub) {
      return;
    }

    hub.stop().catch(() => undefined);
  }

  ngOnDestroy(): void {
    this.authSubscription.unsubscribe();
    this.stop();
  }

  protected createHubConnection(accessTokenFactory: () => string): HubConnection {
    return new HubConnectionBuilder()
      // The default Information level logs the full WebSocket URL, including the
      // JWT supplied through ?access_token=. Warning/Error keeps tokens out of the
      // browser console while still surfacing real failures.
      .configureLogging(environment.production ? LogLevel.Error : LogLevel.Warning)
      .withUrl(`${environment.apiUrl}/hubs/orders`, { accessTokenFactory })
      .withAutomaticReconnect()
      .build();
  }

  private canConnect(): boolean {
    const role = this.auth.getUserRole();
    return this.auth.isLoggedIn() && (role === 'Admin' || role === 'Manager');
  }
}
