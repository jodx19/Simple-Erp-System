import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ErpApiClient, Product, ProductCreateDto } from '../api/erp.api';

@Injectable({ providedIn: 'root' })
export class ProductService {
  private api = inject(ErpApiClient);

  getProducts(): Observable<Product[]> {
    return this.api.productsAll();
  }

  getProductById(id: number): Observable<Product> {
    return this.api.productsGET(id);
  }

  addProduct(product: ProductCreateDto): Observable<Product> {
    return this.api.productsPOST(product);
  }

  updateProduct(id: number, product: ProductCreateDto): Observable<void> {
    return this.api.productsPUT(id, product);
  }

  deleteProduct(id: number): Observable<void> {
    return this.api.productsDELETE(id);
  }

  toggleStatus(product: Product): Observable<void> {
    return this.api.productsPUT(product.id!, this.toUpdatePayload(product, !product.isActive));
  }

  archiveProduct(id: number, currentProduct: Product): Observable<void> {
    return this.api.productsPUT(id, this.toUpdatePayload(currentProduct, false));
  }

  /**
   * The PUT endpoint replaces the stored record, so every field the form does not
   * expose must be sent back unchanged. RowVersion makes the update concurrency-safe.
   */
  private toUpdatePayload(product: Product, isActive: boolean): ProductCreateDto {
    return {
      name: product.name,
      sku: product.sku,
      barcode: product.barcode,
      description: product.description,
      price: product.price,
      stockQuantity: product.stockQuantity,
      lowStockThreshold: product.lowStockThreshold,
      categoryId: product.categoryId,
      supplierId: product.supplierId,
      imageUrl: product.imageUrl,
      isActive,
      rowVersion: product.rowVersion,
    };
  }
}
