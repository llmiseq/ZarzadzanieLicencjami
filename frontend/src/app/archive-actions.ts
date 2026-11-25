import { Column } from './models';

// Reguły opisują pola starego i nowego rekordu w jednej parze archiwizacji.
export type ArchiveStage = 'archived' | 'new';
export interface ArchiveAction {
  mode: 'set' | 'copy';
  sourceColumnId: string | null;
  value: unknown;
}
export interface ArchiveFieldRule {
  columnName: string;
  isEditable: boolean;
  isNewEditable: boolean;
  isAutomated: boolean;
  defaultValue: unknown;
  sourceColumnId?: string | null;
  newRecordAction?: ArchiveAction | null;
}

export function actionFor(rule: ArchiveFieldRule, stage: ArchiveStage): ArchiveAction | null {
  if (stage === 'new') return rule.newRecordAction ?? null;
  if (!rule.isAutomated) return null;
  return { mode: rule.sourceColumnId ? 'copy' : 'set', sourceColumnId: rule.sourceColumnId ?? null, value: rule.defaultValue };
}

export function compatibleSource(source: Column, target: Column): boolean {
  const textTypes = new Set(['VARCHAR', 'TEXT']);
  const sameType = source.dataType === target.dataType ||
    (textTypes.has(source.dataType) && textTypes.has(target.dataType));
  return !source.isPrimaryKey && !source.isAutoIncrement && sameType;
}

// Both stages copy from the record as it was when the user clicked Archiwizuj.
// The new draft starts with any manual edits already made to the archived draft.
export function archiveDraftFor(stage: ArchiveStage, columns: Column[], rules: ArchiveFieldRule[],
  original: Record<string, unknown>, base = original): Record<string, unknown> {
  const draft: Record<string, unknown> = Object.create(null);
  for (const target of columns) {
    if (target.isPrimaryKey || target.isAutoIncrement) continue;
    draft[target.name] = base[target.name];
    const rule = rules.find(r => r.columnName === target.name);
    const action = rule && actionFor(rule, stage);
    if (!action) continue;
    if (action.mode === 'set') {
      draft[target.name] = action.value;
    } else {
      const source = columns.find(col => col.id === action.sourceColumnId && compatibleSource(col, target));
      if (!source) throw new Error('Popraw pole źródłowe w automatyzacji dla pola „' + target.name + '”.');
      draft[target.name] = original[source.name];
    }
  }
  return draft;
}

export function inputValue(column: Column, text: string): unknown {
  if (text === '') return column.isNullable ? null : '';
  if (['INTEGER','BIGINT','DECIMAL','NUMERIC','DOUBLE PRECISION'].includes(column.dataType)) {
    const number = Number(text);
    if (!Number.isFinite(number) || (['BIGINT','INTEGER'].includes(column.dataType) && !Number.isSafeInteger(number))) return text;
    return number;
  }
  return text;
}
