import { Component, OnInit, OnDestroy, inject, ChangeDetectionStrategy, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MatTableModule } from '@angular/material/table';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatChipsModule } from '@angular/material/chips';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDividerModule } from '@angular/material/divider';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatMenuModule } from '@angular/material/menu';
import { NgChartsModule } from 'ng2-charts';
import { ChartConfiguration } from 'chart.js';
import { Subscription } from 'rxjs';
import { RouterLink } from '@angular/router';
import { ErpApiClient, Order } from '../../../core/api/erp.api';
import { OrderRealtimeService } from '../../../core/services/order-realtime.service';

@Component({
  selector: 'app-orders-list',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    MatTableModule,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatChipsModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    MatDividerModule,
    MatSidenavModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatMenuModule,
    RouterLink,
    NgChartsModule
  ],
  templateUrl: './orders-list.component.html',
  styleUrl: './orders-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class OrdersListComponent implements OnInit, OnDestroy {
  private api = inject(ErpApiClient);
  private cdr = inject(ChangeDetectorRef);
  private realtime = inject(OrderRealtimeService);
  private realtimeSub?: Subscription;

  orders: Order[] = [];
  filteredOrders: Order[] = [];
  displayedColumns: string[] = ['customer', 'date', 'amount', 'status', 'actions'];
  isLoading = true;
  hasError = false;

  // --- KPI Metrics ---
  ordersToday = 0;
  revenueToday = 0;
  pendingOrdersCount = 0;
  shippedOrdersCount = 0;

  // Real day-over-day change in %, or null when there is no previous-day data.
  ordersTrend: number | null = null;
  revenueTrend: number | null = null;

  // --- Chart Configurations ---
  public ordersTrendChartData: ChartConfiguration<'line'>['data'] = {
    labels: [],
    datasets: [{
      data: [],
      label: 'Orders',
      borderColor: '#f97316',
      backgroundColor: 'rgba(249, 115, 22, 0.1)',
      borderWidth: 3,
      tension: 0.4,
      fill: true,
      pointBackgroundColor: '#f97316',
      pointBorderColor: '#fff',
      pointHoverBackgroundColor: '#fff',
      pointHoverBorderColor: '#f97316'
    }]
  };

  public statusDistributionChartData: ChartConfiguration<'doughnut'>['data'] = {
    labels: ['Pending', 'Processing', 'Shipped', 'Cancelled'],
    datasets: [{
      data: [0, 0, 0, 0],
      backgroundColor: ['#facc15', '#3b82f6', '#22c55e', '#ef4444'],
      hoverBackgroundColor: ['#fde047', '#60a5fa', '#4ade80', '#f87171'],
      borderWidth: 0,
      hoverOffset: 4
    }]
  };

  public mainChartOptions: ChartConfiguration['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: {
        display: false
      },
      tooltip: {
        backgroundColor: 'rgba(15, 23, 42, 0.9)',
        titleColor: '#fff',
        bodyColor: '#cbd5e1',
        padding: 12,
        cornerRadius: 8,
        displayColors: true
      }
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: { color: '#94a3b8' }
      },
      y: {
        grid: { color: 'rgba(255, 255, 255, 0.05)' },
        ticks: { color: '#94a3b8' },
        border: { display: false }
      }
    }
  };

  public doughnutChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    cutout: '75%',
    plugins: {
      legend: {
        position: 'right',
        labels: {
          color: '#94a3b8',
          usePointStyle: true,
          padding: 20,
          font: { size: 12 }
        }
      }
    }
  };

  // Filters
  searchTerm = '';
  statusFilter = 'all';
  paymentFilter = 'all';
  dateRangeFilter = '7'; // Default 7 days

  selectedOrder: Order | null = null;

  ngOnInit(): void {
    this.loadOrders();
    this.realtime.start();
    this.realtimeSub = this.realtime.newOrder$.subscribe(() => this.loadOrders(true));
  }

  ngOnDestroy(): void {
    this.realtimeSub?.unsubscribe();
  }

  loadOrders(silent = false): void {
    if (!silent) {
      this.isLoading = true;
      this.hasError = false;
      this.cdr.detectChanges();
    }

    this.api.ordersAll().subscribe({
      next: (data) => {
        this.hasError = false;
        this.orders = [...data].sort((a, b) => 
          new Date(b.orderDate!).getTime() - new Date(a.orderDate!).getTime()
        );
        
        this.calculateDashboards(this.orders);

        this.applyFilters();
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

  private calculateDashboards(orders: Order[]): void {
    const today = new Date();
    today.setHours(0, 0, 0, 0);

    let todayOrders = 0;
    let todayRev = 0;
    let yesterdayOrders = 0;
    let yesterdayRev = 0;

    // Status counters: 0=Pending, 1=Processing/Shipped, 2=Delivered, 3=Cancelled
    // (Mapping slightly adjusted for the visual distribution)
    let pending = 0;
    let processing = 0;
    let shipped = 0;
    let cancelled = 0;

    const yesterday = new Date(today);
    yesterday.setDate(yesterday.getDate() - 1);

    // Trend grouping logic (last 7 days)
    const trendMap = new Map<string, number>();
    for (let i = 6; i >= 0; i--) {
      const d = new Date();
      d.setDate(d.getDate() - i);
      trendMap.set(d.toLocaleDateString(undefined, { weekday: 'short' }), 0);
    }

    orders.forEach(o => {
      const orderDate = new Date(o.orderDate!);
      orderDate.setHours(0, 0, 0, 0);

      // KPIs (today) and day-over-day comparison (yesterday)
      if (orderDate.getTime() === today.getTime()) {
        todayOrders++;
        todayRev += (o.totalAmount || 0);
      } else if (orderDate.getTime() === yesterday.getTime()) {
        yesterdayOrders++;
        yesterdayRev += (o.totalAmount || 0);
      }

      // Statuses (mapped to our UI requirements)
      if (o.status === 0) pending++;        // Pending
      else if (o.status === 1) processing++; // Processing / shipped logic split for UI
      else if (o.status === 2) shipped++;    // Delivered visually mapped as shipped
      else if (o.status === 3) cancelled++;  // Cancelled

      // Trends
      const dayName = orderDate.toLocaleDateString(undefined, { weekday: 'short' });
      if (trendMap.has(dayName)) {
        trendMap.set(dayName, trendMap.get(dayName)! + 1);
      }
    });

    this.ordersToday = todayOrders;
    this.revenueToday = todayRev;
    this.pendingOrdersCount = pending;
    this.shippedOrdersCount = shipped;

    // Only compute a comparison when yesterday actually had orders/revenue;
    // otherwise there is no baseline and the UI shows a neutral empty state.
    this.ordersTrend = yesterdayOrders > 0
      ? ((todayOrders - yesterdayOrders) / yesterdayOrders) * 100
      : null;
    this.revenueTrend = yesterdayRev > 0
      ? ((todayRev - yesterdayRev) / yesterdayRev) * 100
      : null;

    // Update Charts
    this.ordersTrendChartData = {
      ...this.ordersTrendChartData,
      labels: Array.from(trendMap.keys()),
      datasets: [{
        ...this.ordersTrendChartData.datasets[0],
        data: Array.from(trendMap.values())
      }]
    };

    this.statusDistributionChartData = {
      ...this.statusDistributionChartData,
      datasets: [{
        ...this.statusDistributionChartData.datasets[0],
        data: [pending, processing, shipped, cancelled]
      }]
    };
  }

  applyFilters(): void {
    this.filteredOrders = this.orders.filter(order => {
      const matchesSearch = !this.searchTerm || 
        order.customerName?.toLowerCase().includes(this.searchTerm.toLowerCase()) ||
        order.id?.toString().includes(this.searchTerm);
      
      const matchesStatus = this.statusFilter === 'all' || 
        order.status?.toString() === this.statusFilter;

      const matchesPayment = this.paymentFilter === 'all' || 
        order.paymentMethod?.toString() === this.paymentFilter;

      let matchesDate = true;
      if (this.dateRangeFilter !== 'all' && order.orderDate) {
        const orderDate = new Date(order.orderDate);
        const cutoff = new Date();
        cutoff.setDate(cutoff.getDate() - parseInt(this.dateRangeFilter, 10));
        matchesDate = orderDate >= cutoff;
      }

      return matchesSearch && matchesStatus && matchesPayment && matchesDate;
    });
  }

  getStatusClass(status: number | undefined): string {
    switch (status) {
      case 0: return 'pill-pending';    // Yellow
      case 1: return 'pill-info';       // Blue (Processing)
      case 2: return 'pill-success';    // Green (Shipped/Delivered)
      case 3: return 'pill-cancelled';  // Red (Cancelled)
      default: return 'pill-info';
    }
  }

  getStatusLabel(status: number | undefined): string {
    switch (status) {
      case 0: return 'Pending';
      case 1: return 'Processing';
      case 2: return 'Shipped';
      case 3: return 'Cancelled';
      default: return 'Unknown';
    }
  }

  /** Formats the real day-over-day change; there is no fabricated fallback. */
  formatTrend(value: number | null): string {
    if (value === null || !isFinite(value)) return 'No data for yesterday';
    const sign = value > 0 ? '+' : '';
    return `${sign}${value.toFixed(1)}% vs yesterday`;
  }

  trendClass(value: number | null): string {
    if (value === null || value === 0) return 'neutral';
    return value > 0 ? 'positive' : 'negative';
  }

  trendIcon(value: number | null): string {
    if (value === null || value === 0) return 'trending_flat';
    return value > 0 ? 'trending_up' : 'trending_down';
  }

  isOrderCritical(order: Order): boolean {
    if (!order.orderDate || order.status !== 0) return false;
    const orderDate = new Date(order.orderDate).getTime();
    const now = new Date().getTime();
    const hoursDiff = (now - orderDate) / (1000 * 60 * 60);
    return hoursDiff > 48; // Critical if pending > 48 hours
  }

  viewOrder(order: Order): void {
    this.selectedOrder = order;
  }

  closeDetails(): void {
    this.selectedOrder = null;
  }

  getCustomerInitials(name: string | undefined): string {
    if (!name) return '?';
    return name.split(' ').map(n => n[0]).join('').toUpperCase().substring(0, 2);
  }

  formatDate(dateStr: string | undefined): string {
    if (!dateStr) return '';
    const date = new Date(dateStr);
    const now = new Date();
    const diff = now.getTime() - date.getTime();
    const days = Math.floor(diff / (1000 * 60 * 60 * 24));

    if (days === 0) return 'Today, ' + date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    if (days === 1) return 'Yesterday';
    return date.toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' });
  }
}
