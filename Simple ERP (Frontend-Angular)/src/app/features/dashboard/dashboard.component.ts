import { Component, OnInit, OnDestroy, inject, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatIconModule } from '@angular/material/icon';
import { MatDividerModule } from '@angular/material/divider';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { NgChartsModule } from 'ng2-charts';
import { ChartConfiguration } from 'chart.js';
import { Subscription, forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { ChangeDetectionStrategy } from '@angular/core';
import { ErpApiClient, Order, DashboardStatsDto, Product } from '../../core/api/erp.api';
import { ProductService } from '../../core/services/product.service';
import { AuthService } from '../../core/services/auth.service';
import { OrderRealtimeService } from '../../core/services/order-realtime.service';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [
    CommonModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatIconModule,
    MatDividerModule,
    MatTableModule,
    MatButtonModule,
    NgChartsModule,
    RouterModule,
  ],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class DashboardComponent implements OnInit, OnDestroy {
  private api = inject(ErpApiClient);
  private cdr = inject(ChangeDetectorRef);
  private productService = inject(ProductService);
  private auth = inject(AuthService);
  private realtime = inject(OrderRealtimeService);
  private realtimeSub?: Subscription;

  // Orders listing, revenue and sales reporting are Admin/Manager-only on the API.
  get canViewOrders(): boolean {
    return this.auth.isInRole(['Admin', 'Manager']);
  }

  /** Revenue/order KPIs are only rendered for roles the Dashboard API populates them for. */
  get canViewOperations(): boolean {
    return this.canViewOrders;
  }

  isLoading = true;
  hasError = false;
  stats: DashboardStatsDto | null = null;
  recentOrders: Order[] = [];
  displayedColumns: string[] = ['customer', 'date', 'amount', 'status'];

  // --- Chart Configurations ---
  public salesChartData: ChartConfiguration<'bar'>['data'] = {
    labels: [],
    datasets: [{ 
      data: [], 
      label: 'Daily Revenue', 
      backgroundColor: '#6366f1', 
      borderRadius: 12,
      maxBarThickness: 32
    }]
  };

  public stockChartData: ChartConfiguration<'doughnut'>['data'] = {
    labels: ['Active Assets', 'Low Stock/Inactive'],
    datasets: [{ 
      data: [0, 0], 
      backgroundColor: ['#10b981', '#f43f5e'], 
      borderColor: 'rgba(15, 23, 42, 0.8)',
      borderWidth: 4,
      hoverOffset: 20
    }]
  };

  public chartOptions: ChartConfiguration['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    scales: {
      x: {
        grid: { display: false },
        ticks: { color: '#94a3b8', font: { size: 11 } }
      },
      y: {
        grid: { display: false },
        border: { display: false },
        ticks: { color: '#94a3b8', font: { size: 11 } }
      }
    },
    plugins: {
      legend: { display: false },
      tooltip: {
        backgroundColor: 'rgba(15, 23, 42, 0.9)',
        titleColor: '#fff',
        bodyColor: '#cbd5e1',
        padding: 12,
        cornerRadius: 12,
        displayColors: false
      }
    }
  };

  ngOnInit(): void {
    this.loadData();
    this.realtime.start();
    this.realtimeSub = this.realtime.newOrder$.subscribe(() => this.loadData(true));
  }

  ngOnDestroy(): void {
    this.realtimeSub?.unsubscribe();
  }

  loadData(silent = false): void {
    if (!silent) {
      this.isLoading = true;
    }
    this.hasError = false;

    // Only request the orders feed when the role is allowed to read it; otherwise
    // the request would 403 and surface an "access denied" notice on every load.
    const orders$ = this.canViewOrders
      ? this.api.ordersAll().pipe(catchError(() => of([] as Order[])))
      : of([] as Order[]);

    forkJoin({
      stats: this.api.dashboard().pipe(catchError(() => of(null))),
      orders: orders$,
      products: this.productService.getProducts().pipe(catchError(() => of([] as Product[])))
    }).subscribe({
      next: ({ stats, orders, products }) => {
        this.hasError = false;
        this.stats = stats;

        // Recent Orders
        this.recentOrders = [...orders].sort((a, b) =>
          new Date(b.orderDate!).getTime() - new Date(a.orderDate!).getTime()
        ).slice(0, 5);

        // Stock Distribution Chart
        const activeCount = products.filter(p => p.isActive !== false).length;
        const inactiveCount = products.length - activeCount;
        this.stockChartData = {
          ...this.stockChartData,
          datasets: [{ ...this.stockChartData.datasets[0], data: [activeCount, inactiveCount] }]
        };

        // Sales Trends Chart. With no orders we still render the last 7 days but with
        // real zero values instead of invented demo numbers.
        const trends = stats?.salesTrends || [];
        const labels = trends.length
          ? trends.map(t => new Date(t.date!).toLocaleDateString(undefined, { weekday: 'short' }))
          : this.lastSevenDayLabels();
        const data = trends.length
          ? trends.map(t => t.amount || 0)
          : labels.map(() => 0);

        this.salesChartData = {
          ...this.salesChartData,
          labels,
          datasets: [{ ...this.salesChartData.datasets[0], data }]
        };

        this.isLoading = false;
        this.cdr.detectChanges();
      },
      error: () => {
        if (!silent) {
          this.hasError = true;
        }
        this.isLoading = false;
        this.cdr.detectChanges();
      }
    });
  }

  private lastSevenDayLabels(): string[] {
    return Array.from({ length: 7 }, (_, index) => {
      const day = new Date();
      day.setDate(day.getDate() - (6 - index));
      return day.toLocaleDateString(undefined, { weekday: 'short' });
    });
  }

  getStatusClass(status: number | undefined): string {
    switch (status) {
      case 0: return 'pill-pending';
      case 1: return 'pill-success';
      case 2: return 'pill-cancelled';
      default: return 'pill-info';
    }
  }

  getStatusLabel(status: number | undefined): string {
    switch (status) {
      case 0: return 'Pending';
      case 1: return 'Completed';
      case 2: return 'Cancelled';
      default: return 'Unknown';
    }
  }
}
