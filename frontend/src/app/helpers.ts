import { QueryFilter } from './models';

// Kod służy do potwierdzenia zamiaru w interfejsie. Nie zastępuje uprawnień w API.
export function makeConfirmationCode(): string {
  const alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
  const bytes = crypto.getRandomValues(new Uint8Array(7));
  return Array.from(bytes, value => alphabet[value % alphabet.length]).join('');
}

export function pageCount(total: number, pageSize: number): number {
  return Math.max(1, Math.ceil(total / Math.max(1, pageSize)));
}

export function inputTypeFor(dataType: string): string {
  if (dataType === 'BOOLEAN') return 'checkbox';
  if (['INTEGER', 'BIGINT', 'DECIMAL', 'NUMERIC', 'DOUBLE PRECISION'].includes(dataType)) return 'number';
  if (dataType === 'DATE') return 'date';
  if (dataType === 'TIME') return 'time';
  if (dataType === 'TIMESTAMP') return 'datetime-local';
  if (dataType === 'TEXT') return 'textarea';
  if (dataType === 'RESOURCE') return 'url';
  return 'text';
}

export function columnIdentifier(value: string): string {
  const normalized = value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/ł/gi, 'l').replace(/[^a-zA-Z0-9]+/g, '_').replace(/^_+|_+$/g, '').toLowerCase();
  return (normalized && !/^[a-z]/.test(normalized) ? 'pole_' : '') + (normalized || '');
}

export function queryParams(page: number, pageSize: number, search: string, sort: string, descending: boolean, filters: QueryFilter[], filterLogic: 'AND'|'OR'='AND'): URLSearchParams {
  const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize), descending: String(descending) });
  if (search) params.set('search', search);
  if (sort) params.set('sort', sort);
  if (filters.length) { params.set('filters', JSON.stringify(filters)); params.set('filterLogic', filterLogic); }
  return params;
}
