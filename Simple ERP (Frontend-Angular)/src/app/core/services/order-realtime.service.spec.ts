import { TestBed } from '@angular/core/testing';
import { HubConnection, HubConnectionBuilder } from '@microsoft/signalr';
import { Subject } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Order } from '../api/erp.api';
import { AuthService } from './auth.service';
import { OrderRealtimeService } from './order-realtime.service';

describe('OrderRealtimeService', () => {
  let service: OrderRealtimeService;
  let auth: {
    getToken: jasmine.Spy;
    getUserRole: jasmine.Spy;
    isLoggedIn: jasmine.Spy;
    logout$: Subject<void>;
  };
  let fakeHub: jasmine.SpyObj<HubConnection>;
  let createConnectionSpy: jasmine.Spy;

  const order = {
    id: 42,
    customerName: 'Walk-in Customer',
    totalAmount: 1200,
    status: 0,
    orderDate: new Date('2026-12-15T10:00:00Z'),
  } as Order;

  beforeEach(() => {
    auth = {
      getToken: jasmine.createSpy('getToken').and.returnValue('jwt-token'),
      getUserRole: jasmine.createSpy('getUserRole').and.returnValue('Admin'),
      isLoggedIn: jasmine.createSpy('isLoggedIn').and.returnValue(true),
      logout$: new Subject<void>(),
    };

    fakeHub = jasmine.createSpyObj<HubConnection>('HubConnection', ['on', 'start', 'stop']);
    fakeHub.start.and.resolveTo();
    fakeHub.stop.and.resolveTo();

    TestBed.configureTestingModule({
      providers: [OrderRealtimeService, { provide: AuthService, useValue: auth }],
    });

    service = TestBed.inject(OrderRealtimeService);
    createConnectionSpy = spyOn(service as any, 'createHubConnection').and.returnValue(fakeHub);
  });

  afterEach(() => {
    service.ngOnDestroy();
    auth.logout$.complete();
  });

  it('does not connect for Employee or unauthenticated sessions', () => {
    auth.getUserRole.and.returnValue('Employee');
    service.start();
    expect(createConnectionSpy).not.toHaveBeenCalled();

    auth.getUserRole.and.returnValue('Admin');
    auth.isLoggedIn.and.returnValue(false);
    service.start();
    expect(createConnectionSpy).not.toHaveBeenCalled();
    expect(fakeHub.start).not.toHaveBeenCalled();
  });

  it('connects for Admin and Manager with the NewOrderReceived handler', async () => {
    service.start();
    expect(createConnectionSpy).toHaveBeenCalledTimes(1);
    expect(fakeHub.on).toHaveBeenCalledWith('NewOrderReceived', jasmine.any(Function));
    expect(fakeHub.start).toHaveBeenCalledTimes(1);
    await Promise.resolve();

    service.stop();
    createConnectionSpy.calls.reset();
    fakeHub.on.calls.reset();
    fakeHub.start.calls.reset();
    auth.getUserRole.and.returnValue('Manager');
    auth.isLoggedIn.and.returnValue(true);

    service.start();
    expect(createConnectionSpy).toHaveBeenCalledTimes(1);
    expect(fakeHub.start).toHaveBeenCalledTimes(1);
  });

  it('reads the current JWT for every connection attempt through accessTokenFactory', () => {
    auth.getToken.and.returnValue('first-token');
    service.start();

    const tokenFactory = createConnectionSpy.calls.mostRecent().args[0] as () => string;
    expect(tokenFactory()).toBe('first-token');

    auth.getToken.and.returnValue('refreshed-token');
    expect(tokenFactory()).toBe('refreshed-token');
  });

  it('forwards NewOrderReceived hub events through newOrder$', () => {
    const received: Order[] = [];
    const sub = service.newOrder$.subscribe((value) => received.push(value));

    service.start();
    const handler = fakeHub.on.calls.mostRecent().args[1] as (value: Order) => void;
    handler(order);

    expect(received).toEqual([order]);
    sub.unsubscribe();
  });

  it('stops the connection on logout', () => {
    service.start();
    auth.logout$.next();

    expect(fakeHub.stop).toHaveBeenCalledTimes(1);
  });

  it('disposes the connection on destroy', () => {
    service.start();
    service.ngOnDestroy();

    expect(fakeHub.stop).toHaveBeenCalledTimes(1);
  });

  it('configures /hubs/orders with token auth, reduced logging and automatic reconnect', () => {
    createConnectionSpy.and.callThrough();
    const prototype = HubConnectionBuilder.prototype as any;
    const built = {} as HubConnection;
    let url = '';
    let options: any;
    let automaticReconnect = false;
    let configuredLogLevel: any;

    spyOn(prototype, 'configureLogging').and.callFake(function (this: any, level: any) {
      configuredLogLevel = level;
      return this;
    });
    spyOn(prototype, 'withUrl').and.callFake(function (this: any, target: string, config: any) {
      url = target;
      options = config;
      return this;
    });
    spyOn(prototype, 'withAutomaticReconnect').and.callFake(function (this: any) {
      automaticReconnect = true;
      return this;
    });
    spyOn(prototype, 'build').and.returnValue(built);

    const result = (service as any).createHubConnection(() => 'token-value');

    expect(result).toBe(built);
    expect(url).toBe(`${environment.apiUrl}/hubs/orders`);
    expect(options.accessTokenFactory()).toBe('token-value');
    expect(automaticReconnect).toBeTrue();
    // Information (2) would print the WebSocket URL (and ?access_token=JWT).
    expect(configuredLogLevel).not.toBe(2);
    expect(configuredLogLevel).toBeGreaterThan(2);
  });
});
