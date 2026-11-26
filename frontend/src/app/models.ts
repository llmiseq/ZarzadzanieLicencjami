// Wspólne modele obszaru pracy. Rekord ma zestaw pól zależny od definicji tabeli.
export interface Column { id?: string; name: string; dataType: string; isPrimaryKey: boolean; isAutoIncrement: boolean; isNullable: boolean; isUnique: boolean; defaultValue?: string | null; position?: number; options?: string[]; }
export interface ArchivedTable { id:string; name:string; description:string; archivedAt:string; columnCount:number; }
export interface ManagedTable { id: string; name: string; description: string; columns: Column[]; }
export interface PageResult { items: Record<string, unknown>[]; page: number; pageSize: number; total: number; }
export interface QueryFilter { column: string; operator: string; value: string; }
export interface HistoryRelation { targetTableId: string; sourceColumnName: string; targetColumnName: string; label: string; conditionColumnName?: string | null; conditionOperator?: string | null; conditionValue?: string | null; conditionSourceColumnName?: string | null; }
export interface HistoryGroupResult { label: string; tableId: string; tableName: string; items: HistoryItemResult[]; }
export interface HistoryItemResult { key: string; values: Record<string, unknown>; children: HistoryGroupResult[]; }
export interface TableViewSettings { activeColumnName: string|null; activeOnlyByDefault: boolean; visibleColumns: string[]; historyRelations: HistoryRelation[]; personalVisibleColumns?: string[]|null; warning?: string|null; }
export interface Employee { workgroupId?:string|null; workgroupName?:string|null; login?:string|null; otpEnabled?:boolean; isArchived?:boolean; archivedAt?:string|null; archivedBy?:string|null; id: string; firstName: string; lastName: string; department: string; position: string; description: string; extraFields: string; permissionsJson?: string; tableIds?: string[]; grants?: { managedTableId: string; columnsJson?: string | null }[]; }

export interface WorkgroupAccessTemplate {
  tableIds: string[];
  permissions: string[];
}

export interface Workgroup {
  id: string;
  name: string;
  description: string;
  hiddenModules: string[];
  supportEnabled: boolean;
  memberCount: number;
  accessTemplate: WorkgroupAccessTemplate | null;
}
