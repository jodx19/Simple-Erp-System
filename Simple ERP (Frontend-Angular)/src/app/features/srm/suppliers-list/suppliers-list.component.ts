import { Component, OnInit, inject, ChangeDetectionStrategy, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MatTableModule } from '@angular/material/table';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDividerModule } from '@angular/material/divider';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { NgChartsModule } from 'ng2-charts';
import { ChartConfiguration } from 'chart.js';
import { ErpApiClient, Supplier } from '../../../core/api/erp.api';

@Component({
  selector: 'app-suppliers-list',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    MatTableModule,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatSidenavModule,
    MatTooltipModule,
    MatDividerModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    NgChartsModule
  ],
  templateUrl: './suppliers-list.component.html',
  styleUrl: './suppliers-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SuppliersListComponent implements OnInit {
  private api = inject(ErpApiClient);
  private cdr = inject(ChangeDetectorRef);

  allSuppliers: Supplier[] = [];
  filteredSuppliers: Supplier[] = [];
  isLoading = true;
  hasError = false;

  displayedColumns = [
    'supplier',
    'contact',
    'category',
    'metrics',
    'status',
    'actions'
  ];

  selectedSupplier: Supplier | null = null;

  // Filters
  searchTerm = '';
  categoryFilter = 'All';
  statusFilter = 'All';
  availableCategories: string[] = [];

  // --- KPI Metrics (all derived from the suppliers API) ---
  totalSuppliers = 0;
  activeSuppliers = 0;
  inactiveSuppliers = 0;
  averageLeadTime = 0;
  topSupplierName = 'N/A';
  outstandingDebt = 0;
  suppliersWithDebt = 0;
  categoriesCovered = 0;

  private readonly chartPalette = ['#ff6600', '#2196f3', '#9c27b0', '#e91e63', '#607d8b', '#4caf50', '#ff9800'];

  // --- Chart Configurations ---

  // 1. Supplier Ratings (Bar) — the stored rating for each supplier.
  public ratingsChartData: ChartConfiguration<'bar'>['data'] = {
    labels: [],
    datasets: [{
      data: [],
      label: 'Rating (out of 5)',
      backgroundColor: '#4caf50',
      borderRadius: 4
    }]
  };
  public ratingsChartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: { legend: { display: false } },
    scales: {
      x: { grid: { display: false }, ticks: { color: '#94a3b8' } },
      y: { grid: { color: 'rgba(255, 255, 255, 0.05)' }, ticks: { color: '#94a3b8' }, border: { display: false }, min: 0, max: 5 }
    }
  };

  // 2. Category Distribution (Doughnut)
  public categoryChartData: ChartConfiguration<'doughnut'>['data'] = {
    labels: [],
    datasets: [{
      data: [],
      backgroundColor: this.chartPalette,
      borderWidth: 0,
      hoverOffset: 4
    }]
  };
  public categoryChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    cutout: '65%',
    plugins: {
      legend: { position: 'right', labels: { color: '#fff', usePointStyle: true, boxWidth: 8 } }
    }
  };

  // 3. Lead Time Comparison (Bar)
  public leadTimeChartData: ChartConfiguration<'bar'>['data'] = {
    labels: [],
    datasets: [{
      data: [],
      label: 'Avg Lead Time (Days)',
      backgroundColor: '#ff9800',
      borderRadius: 4
    }]
  };
  public leadTimeChartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: { legend: { display: false } },
    scales: {
      x: { grid: { display: false }, ticks: { color: '#94a3b8' } },
      y: { grid: { color: 'rgba(255, 255, 255, 0.05)' }, ticks: { color: '#94a3b8' }, border: { display: false } }
    }
  };

  // 4. Status Breakdown (Doughnut) — the real Active flag only.
  public statusChartData: ChartConfiguration<'doughnut'>['data'] = {
    labels: ['Active', 'Inactive'],
    datasets: [{
      data: [0, 0],
      backgroundColor: ['#4caf50', '#9e9e9e'],
      borderWidth: 0,
      hoverOffset: 4
    }]
  };
  public statusChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    cutout: '70%',
    plugins: {
      legend: { position: 'bottom', labels: { color: '#fff', usePointStyle: true, boxWidth: 8 } }
    }
  };

  ngOnInit(): void {
    this.loadSuppliers();
  }

  loadSuppliers(): void {
    this.isLoading = true;
    this.hasError = false;
    this.cdr.detectChanges();

    this.api.suppliersAll().subscribe({
      next: (data) => {
        this.allSuppliers = data || [];
        this.filteredSuppliers = [...this.allSuppliers];
        this.calculateMetrics();
        this.setupCharts();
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

  calculateMetrics() {
    this.totalSuppliers = this.allSuppliers.length;

    let active = 0;
    let totalLeadTime = 0;
    let leadTimeCount = 0;
    let debt = 0;
    let withDebt = 0;
    const categories = new Set<string>();

    this.allSuppliers.forEach(s => {
      if (s.isActive === false) {
        // counted via total - active below
      } else {
        active++;
      }

      if (s.leadTimeDays) {
        totalLeadTime += s.leadTimeDays;
        leadTimeCount++;
      }

      const outstanding = s.outstandingDebts || 0;
      debt += outstanding;
      if (outstanding > 0) withDebt++;

      if (s.supplyCategory) categories.add(s.supplyCategory);
    });

    this.activeSuppliers = active;
    this.inactiveSuppliers = this.totalSuppliers - active;
    this.averageLeadTime = leadTimeCount ? parseFloat((totalLeadTime / leadTimeCount).toFixed(1)) : 0;
    this.outstandingDebt = debt;
    this.suppliersWithDebt = withDebt;
    this.categoriesCovered = categories.size;
    this.availableCategories = Array.from(categories).sort();

    // Best performer = fastest documented lead time (no invented scores).
    const withLeadTime = this.allSuppliers.filter(s => !!s.leadTimeDays);
    if (withLeadTime.length > 0) {
      const top = [...withLeadTime].sort((a, b) => (a.leadTimeDays ?? 0) - (b.leadTimeDays ?? 0))[0];
      this.topSupplierName = top.name || 'N/A';
    } else {
      this.topSupplierName = 'N/A';
    }
  }

  setupCharts() {
    // 1. Ratings
    const rated = [...this.allSuppliers]
      .filter(s => (s.rating || 0) > 0)
      .sort((a, b) => (b.rating || 0) - (a.rating || 0))
      .slice(0, 8);

    this.ratingsChartData = {
      ...this.ratingsChartData,
      labels: rated.map(s => s.name || `Supplier #${s.id}`),
      datasets: [{
        ...this.ratingsChartData.datasets[0],
        data: rated.map(s => s.rating || 0)
      }]
    };

    // 2. Category Breakdown (dynamic — only categories that exist)
    const catCounts = new Map<string, number>();
    this.allSuppliers.forEach(s => {
      const cat = (s.supplyCategory || 'General').trim() || 'General';
      catCounts.set(cat, (catCounts.get(cat) || 0) + 1);
    });
    const categories = Array.from(catCounts.keys());

    this.categoryChartData = {
      ...this.categoryChartData,
      labels: categories,
      datasets: [{
        ...this.categoryChartData.datasets[0],
        data: categories.map(cat => catCounts.get(cat)!),
        backgroundColor: categories.map((_, index) => this.chartPalette[index % this.chartPalette.length])
      }]
    };

    // 3. Lead Time Comparison (only categories with recorded lead times)
    const leadTimesByCat: Record<string, { total: number, count: number }> = {};
    this.allSuppliers.forEach(s => {
      if (!s.leadTimeDays) return;
      const cat = s.supplyCategory || 'General';
      if (!leadTimesByCat[cat]) leadTimesByCat[cat] = { total: 0, count: 0 };
      leadTimesByCat[cat].total += s.leadTimeDays;
      leadTimesByCat[cat].count++;
    });

    const leadLabels = Object.keys(leadTimesByCat).slice(0, 6);
    const leadData = leadLabels.map(cat => {
      const d = leadTimesByCat[cat];
      return parseFloat((d.total / d.count).toFixed(1));
    });

    this.leadTimeChartData = {
      ...this.leadTimeChartData,
      labels: leadLabels,
      datasets: [{
        ...this.leadTimeChartData.datasets[0],
        data: leadData
      }]
    };

    // 4. Status Breakdown
    this.statusChartData = {
      ...this.statusChartData,
      datasets: [{
        ...this.statusChartData.datasets[0],
        data: [this.activeSuppliers, this.inactiveSuppliers]
      }]
    };
  }

  applyFilters() {
    this.filteredSuppliers = this.allSuppliers.filter(s => {
      const term = this.searchTerm.toLowerCase();
      const matchesSearch = !term ||
        s.name?.toLowerCase().includes(term) ||
        s.contactPerson?.toLowerCase().includes(term) ||
        s.email?.toLowerCase().includes(term);

      const matchesCategory = this.categoryFilter === 'All' ||
        (s.supplyCategory || 'General') === this.categoryFilter;

      const status = this.getStatus(s).label.toLowerCase();
      const matchesStatus = this.statusFilter === 'All' || status === this.statusFilter.toLowerCase();

      return matchesSearch && matchesCategory && matchesStatus;
    });
    this.cdr.detectChanges();
  }

  // --- UI Helpers ---

  getInitials(name: string | undefined): string {
    if (!name) return '??';
    return name.substring(0, 2).toUpperCase();
  }

  /** Status is the API's real IsActive flag. */
  getStatus(s: Supplier): { label: string, class: string } {
    return s.isActive === false
      ? { label: 'Inactive', class: 'status-inactive' }
      : { label: 'Active', class: 'status-active' };
  }

  getRatingClass(rating: number | undefined): string {
    const r = rating || 0;
    if (r >= 4) return 'text-green';
    if (r >= 3) return 'text-warn';
    return 'text-red';
  }

  getCategoryColorClass(cat: string | undefined): string {
    const c = (cat || 'general').toLowerCase();
    if (c.includes('electronic')) return 'badge-orange';
    if (c.includes('furniture')) return 'badge-blue';
    if (c.includes('clothing')) return 'badge-purple';
    if (c.includes('food')) return 'badge-pink';
    return 'badge-gray';
  }

  viewProfile(supplier: Supplier): void {
    this.selectedSupplier = supplier;
  }

  closeProfile(): void {
    this.selectedSupplier = null;
  }

  /** Downloads the currently visible rows as a CSV file. */
  exportCsv(): void {
    const header = ['ID', 'Name', 'Contact Person', 'Email', 'Phone', 'Category', 'Rating', 'Lead Time (Days)', 'Outstanding Debt', 'Total Paid', 'Status'];
    const rows = this.filteredSuppliers.map(s => [
      s.id ?? '',
      s.name ?? '',
      s.contactPerson ?? '',
      s.email ?? '',
      s.phoneNumber ?? '',
      s.supplyCategory || 'General',
      s.rating ?? 0,
      s.leadTimeDays ?? '',
      s.outstandingDebts ?? 0,
      s.totalPaid ?? 0,
      this.getStatus(s).label
    ]);

    const escape = (value: unknown) => `"${String(value).replace(/"/g, '""')}"`;
    const csv = [header, ...rows].map(row => row.map(escape).join(',')).join('\r\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);

    const link = document.createElement('a');
    link.href = url;
    link.download = `suppliers-${new Date().toISOString().slice(0, 10)}.csv`;
    link.click();
    URL.revokeObjectURL(url);
  }
}
