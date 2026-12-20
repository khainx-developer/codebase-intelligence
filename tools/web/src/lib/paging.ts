// NFR-3: no list request asks for more than the API maximum (PageLimits.Max).
export const MAX_PAGE_LIMIT = 200;
export const DEFAULT_PAGE_LIMIT = 50;

export function clampLimit(requested: number | undefined): number {
  if (requested === undefined || !Number.isFinite(requested)) {
    return DEFAULT_PAGE_LIMIT;
  }
  return Math.min(Math.max(Math.trunc(requested), 1), MAX_PAGE_LIMIT);
}

export interface PageLike<T> {
  items: T[];
  nextCursor: string | null;
}

// Appends the next page to what is already shown. A page without a cursor ends the list.
export function appendPage<T>(shown: T[], page: PageLike<T>): T[] {
  return [...shown, ...page.items];
}

export function hasMorePages(page: { nextCursor: string | null } | null): boolean {
  return page !== null && page.nextCursor !== null && page.nextCursor !== "";
}
