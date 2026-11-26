import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { environment } from '../environments/environment';
import { ArchivedTable, Column, Employee, ManagedTable, PageResult, QueryFilter, TableViewSettings, HistoryGroupResult } from './models';
import { queryParams } from './helpers';
import { ArchiveFieldRule } from './archive-actions';
export interface AccountHandoff { login:string; temporaryPassword:string; expiresAt:string; recoveryCodes:string[]; }
export interface SessionDeadlines { idleExpiresAt:string; expiresAt:string; serverNow:string; otpEnabled:boolean; requireOtp:boolean; }
export interface AuthSession extends SessionDeadlines { login:string; name:string; role:'Admin'|'User'; employeeId:string|null; alias?:string|null; recoveryCodes?:string[]; }
export interface OtpEnrollment { enrollmentKey:string; qrImage?:string|null; }
export interface PasswordResetRequest { id:string; login:string; createdAt:string; employeeId:string|null; employeeName:string; outcome?:'handled'|'rejected'|null; resolutionReason?:string|null; resolvedAt?:string|null; resolvedBy?:string|null; }
export type SignInResponse = AuthSession | { requiresNewPassword:boolean; requiresOtp:boolean; enrollmentKey?:string; qrImage?:string|null };
export interface TableBackupSettings { enabled:boolean; intervalHours:number; retentionCount:number; }
export interface TableBackupFile { fileName:string; length:number; createdAt:string; }
@Injectable({ providedIn: 'root' })
// Składa adresy i typuje odpowiedzi HTTP. Formularze i obsługa błędów należą do widoków.
export class ApiService {
  private http = inject(HttpClient); private base = environment.apiUrl;
  session() { return this.http.get<AuthSession>(`${this.base}/auth/session`); }
  saveAccountAlias(alias:string) { return this.http.put<{alias:string|null}>(`${this.base}/auth/profile`,{alias}); }
  signIn(login:string,secret:string,newPassword:string|null,recovery:boolean,otp:string|null) {
    return this.http.post<SignInResponse>(`${this.base}/auth/login`,{login,secret,newPassword,recovery,otp});
  }
  requestPasswordReset(login:string) { return this.http.post<{message:string}>(`${this.base}/auth/password-reset-request`,{login}); }
  passwordResetRequests() { return this.http.get<PasswordResetRequest[]>(`${this.base}/admin/password-reset-requests`); }
  passwordResetRequestHistory() { return this.http.get<PasswordResetRequest[]>(`${this.base}/admin/password-reset-requests/history`); }
  resolvePasswordResetRequest(id:string,outcome:'handled'|'rejected',reason:string) { return this.http.post(`${this.base}/admin/password-reset-requests/${id}/resolve`,{outcome,reason}); }
  passwordResetStatus() { return this.http.get<{enabled:boolean}>(`${this.base}/auth/password-reset-request/status`); }
  supportStatus() { return this.http.get<{hiddenModules:string[];enabled:boolean;passwordResetRequestsEnabled:boolean;employeeArchiveEnabled:boolean}>(`${this.base}/support/status`); }
  supportUnreadCount() { return this.http.get<{count:number}>(`${this.base}/support/unread-count`); }
  markActive() { return this.http.post<SessionDeadlines>(`${this.base}/auth/activity`,{}); }
  sessionPolicy() { return this.http.get<{idleMinutes:number;requireOtp:boolean}>(`${this.base}/auth/session-policy`); }
  saveSessionPolicy(idleMinutes:number,requireOtp:boolean) { return this.http.put<void>(`${this.base}/auth/session-policy`,{idleMinutes,requireOtp}); }
  startTwoFactor(currentPassword:string) {
    return this.http.post<OtpEnrollment>(`${this.base}/auth/two-factor/begin`,{currentPassword});
  }
  changeTwoFactor(operation:'enable'|'disable',currentPassword:string,otp:string) {
    return this.http.post<AuthSession>(`${this.base}/auth/two-factor/${operation}`,{currentPassword,otp});
  }
  changePassword(currentPassword:string,newPassword:string,otp:string|null) {
    return this.http.post<AuthSession>(`${this.base}/auth/password`,{currentPassword,newPassword,otp});
  }
  logout() { return this.http.post<void>(`${this.base}/auth/logout`,{}); }
  resetEmployeeCredentials(id:string,resetOtp=false) { return this.http.post<AccountHandoff>(`${this.base}/auth/employees/${id}/reset`,{},{params:{resetOtp}}); }
  renewEmployeeRecovery(id:string) { return this.http.post<void>(`${this.base}/auth/employees/${id}/renew-recovery`,{}); }
  copyTable(id:string,name:string,includeRows:boolean) { return this.http.post<ManagedTable>(`${this.base}/tables/${id}/copy`,{name,includeRows}); }
  tableBackupSettings(id:string) { return this.http.get<TableBackupSettings>(`${this.base}/tables/${id}/backups/settings`); }
  saveTableBackupSettings(id:string,settings:TableBackupSettings) { return this.http.put<void>(`${this.base}/tables/${id}/backups/settings`,settings); }
  tableBackups(id:string) { return this.http.get<TableBackupFile[]>(`${this.base}/tables/${id}/backups`); }
  createTableBackup(id:string) { return this.http.post<void>(`${this.base}/tables/${id}/backups`,{}); }
  tableBackupUrl(id:string,fileName:string) { return `${this.base}/tables/${id}/backups/${encodeURIComponent(fileName)}`; }
  tables() { return this.http.get<ManagedTable[]>(`${this.base}/tables`); }
  generalSettings() { return this.http.get<{timeZoneId:string}>(`${this.base}/settings/general`); }
  currentAccess() { return this.http.get<{permissions:string[];isAdmin:boolean}>(`${this.base}/access/me`); }
  simulateAccess(employeeId:string) { return this.http.get<{employee:string;employeeId:string;department:string;note:string;permissions:string[];tables:{tableId:string;tableName:string;total:number;columns:string[];rows:Record<string,unknown>[]}[]}>(`${this.base}/admin/audit/simulate/${employeeId}`); }
  auditPreview(from:string,to:string,search:string,employeeId:string,{operation='',tableName='',descending=true}={}){
    let params=new HttpParams().set('descending',descending);
    for(const [key,value] of Object.entries({from,to,search,employeeId,operation,tableName})){
      if(value?.trim())params=params.set(key,value.trim());
    }
    return this.http.get<{id:number;createdAt:string;employeeId:string|null;actor:string;department:string|null;operation:string;tableName:string|null;details:string}[]>(`${this.base}/admin/audit/preview`,{params});
  }
  rows(id: string, page: number, pageSize: number, search: string, sort: string, descending: boolean, filters: QueryFilter[], filterLogic:'AND'|'OR', includeInactive=false) {
    const params = new HttpParams({fromString: queryParams(page,pageSize,search,sort,descending,filters,filterLogic).toString()}).set('includeInactive', includeInactive);
    return this.http.get<PageResult>(`${this.base}/tables/${id}/rows`, { params });
  }
  record(id:string,key:string) { return this.http.get<PageResult>(`${this.base}/tables/${id}/record/${encodeURIComponent(key)}`); }
  createTable(body: {name:string;description:string;columns:Column[]}) { return this.http.post<ManagedTable>(`${this.base}/tables`, body); }
  updateTable(id:string,name:string,description:string) { return this.http.patch(`${this.base}/tables/${id}`, {name,description}); }
  addColumn(id:string, body:Column) { return this.http.post(`${this.base}/tables/${id}/columns`, body); }
  reorderColumns(id:string,names:string[]) { return this.http.patch(`${this.base}/tables/${id}/columns/order`, names); }
  deleteColumn(id:string, name:string) { return this.http.delete(`${this.base}/tables/${id}/columns/${encodeURIComponent(name)}?confirmDataLoss=true`); }
  renameColumn(id:string,name:string,newName:string) { return this.http.patch(`${this.base}/tables/${id}/columns/${encodeURIComponent(name)}/rename`, {newName}); }
  changeType(id:string,name:string,dataType:string) { return this.http.patch<{clearedValues:number;nullabilityRelaxed:boolean;defaultRemoved:boolean}>(`${this.base}/tables/${id}/columns/${encodeURIComponent(name)}/type`, {dataType}); }
  updateColumnProperties(id:string,name:string,body:{isPrimaryKey:boolean;isNullable:boolean;isUnique:boolean;defaultValue:string|null}) { return this.http.patch(`${this.base}/tables/${id}/columns/${encodeURIComponent(name)}/properties`, body); }
  deleteTable(id:string) { return this.http.delete(`${this.base}/tables/${id}?confirmDataLoss=true`); }
  insert(id:string, values:Record<string,unknown>) { return this.http.post<{key:string|null}>(`${this.base}/tables/${id}/rows`, values); }
  update(id:string,key:unknown, values:Record<string,unknown>) { return this.http.put(`${this.base}/tables/${id}/rows/${encodeURIComponent(String(key))}`, values); }
  recordAttachments(id:string,key:unknown) { return this.http.get<{id:string;fileName:string;contentType:string;length:number;createdAt:string;resourceUrl:string|null}[]>(`${this.base}/tables/${id}/rows/${encodeURIComponent(String(key))}/attachments`); }
  uploadRecordAttachment(id:string,key:unknown,file:File) { const body=new FormData();body.append('file',file,file.name);return this.http.post(`${this.base}/tables/${id}/rows/${encodeURIComponent(String(key))}/attachments`,body); }
  addRecordResourceLink(id:string,key:unknown,name:string,url:string) { return this.http.post(`${this.base}/tables/${id}/rows/${encodeURIComponent(String(key))}/attachments/link`,{name,url}); }
  downloadRecordAttachment(id:string,key:unknown,attachmentId:string) { return this.http.get(`${this.base}/tables/${id}/rows/${encodeURIComponent(String(key))}/attachments/${attachmentId}`,{responseType:'blob'}); }
  previewRecordAttachment(id:string,attachmentId:string) { return this.http.get(`${this.base}/tables/${id}/attachments/${attachmentId}`,{responseType:'blob'}); }
  deleteRecordAttachment(id:string,key:unknown,attachmentId:string) { return this.http.delete(`${this.base}/tables/${id}/rows/${encodeURIComponent(String(key))}/attachments/${attachmentId}`); }
  changeBuffer() { return this.http.get<{id:string;managedTableId:string;tableName:string;recordKey:string;operation:'UPDATE'|'UPDATE_UNDO'|'DELETE'|'RESTORE_UNDO'|'ARCHIVE'|'ARCHIVE_UNDO';createdAt:string;expiresAt:string;valuesJson:string|null;attachmentCount:number}[]>(`${this.base}/admin/change-buffer`); }
  changeBufferLogs(id:string) { return this.http.get<{id:number;createdAt:string;actor:string;operation:string;tableName:string|null;details:string}[]>(`${this.base}/admin/change-buffer/${id}/logs`); }
  restoreBufferedChange(id:string) { return this.http.post<{restored:boolean;reversedOperation?:string;warning?:string}>(`${this.base}/admin/change-buffer/${id}/restore`,{}); }
  backupSettings() { return this.http.get<{enabled:boolean;intervalHours:number;retentionCount:number}>(`${this.base}/admin/backups/settings`); }
  saveBackupSettings(body:{enabled:boolean;intervalHours:number;retentionCount:number}) { return this.http.put(`${this.base}/admin/backups/settings`,body); }
  backups() { return this.http.get<{fileName:string;length:number;createdAt:string;isValid:boolean}[]>(`${this.base}/admin/backups`); }
  openBackupPreview(fileName:string) { return this.http.post<{token:string;fileName:string;expiresAt:string;confirmationCode:string;tables:{schemaName:string;tableName:string;estimatedRows:number}[]}>(`${this.base}/admin/backups/${encodeURIComponent(fileName)}/preview`,{}); }
  compareBackups(beforeFileName:string,afterFileName:string) { return this.http.post<{beforeFileName:string;afterFileName:string;tables:{schemaName:string;tableName:string;changeKind:string;beforeRows:number|null;afterRows:number|null;addedColumns:string[];removedColumns:string[];changedColumns:string[]}[]}>(`${this.base}/admin/backups/compare`,{beforeFileName,afterFileName}); }
  backupPreviewTable(token:string,schema:string,table:string,page:number,pageSize:number,confirmation:string) { const params=new HttpParams().set('schema',schema).set('table',table).set('page',page).set('pageSize',pageSize).set('confirmation',confirmation);return this.http.get<{schemaName:string;tableName:string;estimatedRows:number;page:number;pageSize:number;hasMore:boolean;rows:Record<string,unknown>[]}>(`${this.base}/admin/backups/preview/${encodeURIComponent(token)}/table`,{params}); }
  closeBackupPreview(token:string) { return this.http.delete(`${this.base}/admin/backups/preview/${encodeURIComponent(token)}`); }
  createBackup() { return this.http.post<{fileName:string}>(`${this.base}/admin/backups/create`,{}); }
  downloadBackup(fileName:string) { return this.http.get(`${this.base}/admin/backups/${encodeURIComponent(fileName)}/download`,{responseType:'blob'}); }
  backupRestoreChallenge(purpose:'upload'|'saved') { return this.http.post<{token:string;code:string;expiresAt:string}>(`${this.base}/admin/backups/restore/challenge`,{purpose}); }
  restoreBackup(file:File,challengeToken:string,confirmationCode:string) { const form=new FormData();form.append('file',file,file.name);form.append('challengeToken',challengeToken);form.append('confirmationCode',confirmationCode);return this.http.post(`${this.base}/admin/backups/restore`,form); }
  restoreStoredBackup(fileName:string,challengeToken:string,confirmationCode:string) { return this.http.post(`${this.base}/admin/backups/${encodeURIComponent(fileName)}/restore`,{challengeToken,confirmationCode}); }
  archivedTables() { return this.http.get<ArchivedTable[]>(`${this.base}/tables/archive`); }
  setTableArchived(id:string, archive:boolean) {
    return this.http.post(`${this.base}/tables/${id}/${archive?'archive':'restore'}`, {});
  }
  archiveBatch(id:string, items:{key:string;archivedValues:Record<string,unknown>;newValues:Record<string,unknown>}[]) { return this.http.post<{createdIds:unknown[]}>(`${this.base}/tables/${id}/rows/archive-batch`, items); }
  archiveConfig(id:string) { return this.http.get<ArchiveFieldRule[]>(`${this.base}/tables/${id}/archive-config`); }
  saveArchiveConfig(id:string, rules:ArchiveFieldRule[]) { return this.http.put(`${this.base}/tables/${id}/archive-config`, rules); }
  viewSettings(id:string) { return this.http.get<TableViewSettings>(`${this.base}/tables/${id}/view-settings`); }
  saveViewSettings(id:string, settings:TableViewSettings) { return this.http.put(`${this.base}/tables/${id}/view-settings`, settings); }
  savePersonalColumns(id:string, names:string[]) { return this.http.put(`${this.base}/tables/${id}/personal-columns`, names); }
  clearPersonalColumns(id:string) { return this.http.delete(`${this.base}/tables/${id}/personal-columns`); }
  rowHistory(id:string,key:unknown) { return this.http.get<{sourceTable:string;sourceKey:string;groups:HistoryGroupResult[];truncated:boolean;visitedItems:number}>(`${this.base}/tables/${id}/rows/${encodeURIComponent(String(key))}/history`); }
  recordActivity(id:string,key:unknown) { return this.http.get<{events:{id:number;actor:string|null;operation:string;details:string;createdAt:string}[];attachments:{id:string;fileName:string;createdAt:string;resourceUrl:string|null}[]}>(`${this.base}/tables/${id}/rows/${encodeURIComponent(String(key))}/activity`); }
  deleteRow(id:string,key:unknown) { return this.http.delete(`${this.base}/tables/${id}/rows/${encodeURIComponent(String(key))}`); }
  export(id:string, search:string, sort:string, descending:boolean, filters:QueryFilter[], filterLogic:'AND'|'OR', includeInactive=false) { let params=new HttpParams().set('includeInactive',includeInactive); if(search)params=params.set('search',search); if(sort)params=params.set('sort',sort); params=params.set('descending',descending); if(filters.length){params=params.set('filters',JSON.stringify(filters));params=params.set('filterLogic',filterLogic);} return this.http.get(`${this.base}/tables/${id}/export`, {params, responseType:'blob'}); }
  workgroups() { return this.http.get<{id:string;name:string}[]>(`${this.base}/admin/workgroups`); }
  employees() { return this.http.get<Employee[]>(`${this.base}/admin/employees`); }
  archivedEmployees() { return this.http.get<(Employee & {archivedAt:string;archivedBy:string|null})[]>(`${this.base}/admin/employees/archive`); }
  archiveEmployee(id:string) { return this.http.post(`${this.base}/admin/employees/${id}/archive`,{}); }
  deleteEmployeePermanently(id:string) { return this.http.delete(`${this.base}/admin/employees/${id}/permanent`); }
  restoreEmployee(id:string) { return this.http.post(`${this.base}/admin/employees/${id}/restore`,{}); }
  addEmployee(body:Partial<Employee>) { return this.http.post<{id:string;handoff:AccountHandoff}>(`${this.base}/admin/employees`,body); }
  updateEmployee(id:string,body:Partial<Employee>) { return this.http.put(`${this.base}/admin/employees/${id}`,body); }
  audit(page=1,pageSize=500) { return this.http.get<{items:{id:number;actor:string|null;employeeId:string|null;department:string|null;operation:string;tableName:string|null;createdAt:string;details:string}[];total:number}>(`${this.base}/admin/audit?page=${page}&pageSize=${pageSize}`); }
}
