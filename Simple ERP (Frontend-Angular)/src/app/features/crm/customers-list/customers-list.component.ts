import { Component, OnInit, inject, ChangeDetectionStrategy, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { MatTableModule } from '@angular/material/table';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatDividerModule } from '@angular/material/divider';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { MatInputModule } from '@angular/material/input';
import { MatSidenavModule } from '@angular/material/sidenav';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NgChartsModule } from 'ng2-charts';
import { ChartConfiguration } from 'chart.js';
import { ErpApiClient, Customer } from '../../../core/api/erp.api';

@Component({
  selector: 'app-customers-list',
  standalone: true,
  imports: [
    CommonModule,
    MatTableModule,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatDividerModule,
    MatTooltipModule,
    MatFormFieldModule,
    MatSelectModule,
    MatInputModule,
    MatSidenavModule,
    FormsModule,
    RouterLink,
    NgChartsModule
  ],
  templateUrl: './customers-list.component.html',
  styleUrl: './customers-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CustomersListComponent implements OnInit {
  private api = inject(ErpApiClient);
  private cdr = inject(ChangeDetectorRef);

  customers: Customer[] = [];
  filteredCustomers: Customer[] = [];
  isLoading = true;
  hasError = false;

  displayedColumns = [
    'customer',
    'contact',
    'loyalty',
    'joined',
    'status',
    'actions'
  ];

  // --- KPI Metrics (all derived from the customers API) ---
  totalCustomers = 0;
  activeCustomers = 0;
  inactiveCustomers = 0;
  newCustomersThisMonth = 0;
  vipCustomersCount = 0;

  // --- Chart Configurations ---
  // 1. Customer Growth Trend (Line) — registrations per day, last 7 days.
  public growthChartData: ChartConfiguration<'line'>['data'] = {
    labels: [],
    datasets: [{
      data: [],
      label: 'New Customers',
      borderColor: '#3b82f6',
      backgroundColor: 'rgba(59, 130, 246, 0.1)',
      borderWidth: 2,
      tension: 0.4,
      fill: true
    }]
  };

  public growthChartOptions: ChartConfiguration['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: { legend: { display: false } },
    scales: {
      x: { grid: { display: false }, ticks: { color: '#94a3b8' } },
      y: {
        grid: { color: 'rgba(255, 255, 255, 0.05)' },
        ticks: { color: '#94a3b8', precision: 0 },
        border: { display: false }
      }
    }
  };

  // 2. Loyalty Tier Distribution (Doughnut)
  public tierChartData: ChartConfiguration<'doughnut'>['data'] = {
    labels: ['Bronze', 'Silver', 'Gold', 'VIP'],
    datasets: [{
      data: [0, 0, 0, 0],
      backgroundColor: ['#d97706', '#94a3b8', '#eab308', '#ec4899'],
      hoverBackgroundColor: ['#f59e0b', '#cbd5e1', '#facc15', '#f472b6'],
      borderWidth: 0,
      hoverOffset: 4
    }]
  };

  public tierChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    cutout: '70%',
    plugins: {
      legend: { position: 'right', labels: { color: '#94a3b8', usePointStyle: true, font: { size: 11 } } }
    }
  };

  // 3. Top Customers by Loyalty Points (Horizontal Bar)
  public topCustomersChartData: ChartConfiguration<'bar'>['data'] = {
    labels: [],
    datasets: [{
      data: [],
      backgroundColor: '#a855f7',
      borderRadius: 4
    }]
  };

  public topCustomersChartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    indexAxis: 'y',
    plugins: { legend: { display: false } },
    scales: {
      x: {
        grid: { color: 'rgba(255, 255, 255, 0.05)' },
        ticks: { color: '#94a3b8', precision: 0 },
        border: { display: false }
      },
      y: { grid: { display: false }, ticks: { color: '#94a3b8' } }
    }
  };

  // 4. Active vs Inactive accounts (Doughnut)
  public activityChartData: ChartConfiguration<'doughnut'>['data'] = {
    labels: ['Active', 'Inactive'],
    datasets: [{
      data: [0, 0],
      backgroundColor: ['#22c55e', '#64748b'],
      hoverBackgroundColor: ['#4ade80', '#94a3b8'],
      borderWidth: 0,
      hoverOffset: 4
    }]
  };

  public activityChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    cutout: '70%',
    plugins: {
      legend: { position: 'right', labels: { color: '#94a3b8', usePointStyle: true, font: { size: 11 } } }
    }
  };

  // --- Filtering properties ---
  searchTerm = '';
  statusFilter = 'all';
  tierFilter = 'all';

  selectedCustomer: Customer | null = null;

  ngOnInit(): void {
    this.loadCustomers();
  }

  loadCustomers(): void {
    this.isLoading = true;
    this.hasError = false;
    this.cdr.detectChanges();

    this.api.customersAll().subscribe({
      next: (data) => {
        this.customers = data;
        this.calculateAnalytics(data);
        this.applyFilters();
        this.isLoading = false;
        this.cdr.detectChanges();
      },
      error: () => {
        this.hasError = true;
        this.isLoading = false;
        this.cdr.detectChanges();
      }
    });
  }

  private calculateAnalytics(customers: Customer[]): void {
    this.totalCustomers = customers.length;

    const now = new Date();
    const monthStart = new Date(now.getFullYear(), now.getMonth(), 1);

    let active = 0;
    let inactive = 0;
    let newThisMonth = 0;
    let vip = 0;
    let bronze = 0;
    let silver = 0;
    let gold = 0;

    // Last 7 days keyed by calendar day so registrations map to real days only.
    const growth = new Map<string, number>();
    for (let i = 6; i >= 0; i--) {
      const day = new Date();
      day.setHours(0, 0, 0, 0);
      day.setDate(day.getDate() - i);
      growth.set(day.toDateString(), 0);
    }
    const growthKeys = Array.from(growth.keys());

    customers.forEach(c => {
      if (c.isActive === false) inactive++;
      else active++;

      const points = c.loyaltyPoints || 0;
      if (points > 5000) vip++;
      else if (points > 2000) gold++;
      else if (points > 500) silver++;
      else bronze++;

      if (c.createdAt) {
        const created = new Date(c.createdAt);
        if (created >= monthStart) newThisMonth++;

        const dayKey = new Date(created.getFullYear(), created.getMonth(), created.getDate()).toDateString();
        if (growth.has(dayKey)) {
          growth.set(dayKey, growth.get(dayKey)! + 1);
        }
      }
    });

    this.activeCustomers = active;
    this.inactiveCustomers = inactive;
    this.newCustomersThisMonth = newThisMonth;
    this.vipCustomersCount = vip;

    this.growthChartData = {
      ...this.growthChartData,
      labels: growthKeys.map(key => new Date(key).toLocaleDateString(undefined, { weekday: 'short' })),
      datasets: [{
        ...this.growthChartData.datasets[0],
        data: growthKeys.map(key => growth.get(key)!)
      }]
    };

    this.tierChartData = {
      ...this.tierChartData,
      datasets: [{
        ...this.tierChartData.datasets[0],
        data: [bronze, silver, gold, vip]
      }]
    };

    const top = [...customers]
      .sort((a, b) => (b.loyaltyPoints || 0) - (a.loyaltyPoints || 0))
      .slice(0, 5);

    this.topCustomersChartData = {
      ...this.topCustomersChartData,
      labels: top.map(c => c.name || `Customer #${c.id}`),
      datasets: [{
        ...this.topCustomersChartData.datasets[0],
        data: top.map(c => c.loyaltyPoints || 0)
      }]
    };

    this.activityChartData = {
      ...this.activityChartData,
      datasets: [{
        ...this.activityChartData.datasets[0],
        data: [active, inactive]
      }]
    };
  }

  applyFilters(): void {
    this.filteredCustomers = this.customers.filter(c => {
      const term = this.searchTerm.toLowerCase();
      const matchSearch = !term ||
        c.name?.toLowerCase().includes(term) ||
        c.email?.toLowerCase().includes(term) ||
        c.phone?.toLowerCase().includes(term) ||
        c.id?.toString().includes(term);

      const matchStatus = this.statusFilter === 'all' ||
        (this.statusFilter === 'active' && c.isActive !== false) ||
        (this.statusFilter === 'inactive' && c.isActive === false);

      const tier = this.getLoyaltyTier(c.loyaltyPoints).label.toLowerCase();
      const matchTier = this.tierFilter === 'all' || tier === this.tierFilter;

      return matchSearch && matchStatus && matchTier;
    });
  }

  // --- Display Helpers ---
  getInitials(name: string | undefined): string {
    if (!name) return '?';
    return name.split(' ').map(n => n[0]).join('').substring(0, 2).toUpperCase();
  }

  getLoyaltyTier(points: number | undefined): { label: string, class: string } {
    const p = points || 0;
    if (p > 5000) return { label: 'VIP', class: 'vip' };
    if (p > 2000) return { label: 'Gold', class: 'gold' };
    if (p > 500) return { label: 'Silver', class: 'silver' };
    return { label: 'Bronze', class: 'bronze' };
  }

  /** Account status comes from the API's IsActive flag — nothing is invented. */
  getStatus(customer: Customer): { label: string, class: string } {
    return customer.isActive === false
      ? { label: 'Inactive', class: 'status-inactive' }
      : { label: 'Active', class: 'status-active' };
  }

  viewProfile(customer: Customer): void {
    this.selectedCustomer = customer;
  }

  closeProfile(): void {
    this.selectedCustomer = null;
  }

  /** Downloads the currently visible rows as a CSV file. */
  exportCsv(): void {
    const header = ['ID', 'Name', 'Email', 'Phone', 'Loyalty Points', 'Tier', 'Status', 'Joined'];
    const rows = this.filteredCustomers.map(c => [
      c.id ?? '',
      c.name ?? '',
      c.email ?? '',
      c.phone ?? '',
      c.loyaltyPoints ?? 0,
      this.getLoyaltyTier(c.loyaltyPoints).label,
      this.getStatus(c).label,
      c.createdAt ? new Date(c.createdAt).toISOString().slice(0, 10) : ''
    ]);

    const escape = (value: unknown) => `"${String(value).replace(/"/g, '""')}"`;
    const csv = [header, ...rows].map(row => row.map(escape).join(',')).join('\r\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);

    const link = document.createElement('a');
    link.href = url;
    link.download = `customers-${new Date().toISOString().slice(0, 10)}.csv`;
    link.click();
    URL.revokeObjectURL(url);
  }
}
