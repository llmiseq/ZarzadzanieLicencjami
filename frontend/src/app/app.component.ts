import { DEFAULT_EMPLOYEE_PERMISSIONS, PERMISSION_GROUPS } from './employee-permissions';
import { WorkgroupsComponent } from './workgroups.component';
import { WORKSPACE_MODULES } from './workspace-modules';
import { ActivityDay, AuditItem, buildActivityDays } from './audit-activity';
import { appPreferences, isTutorialPreview, sendTutorialAction, tutorialPreviewView } from './tutorial-preview';
import { Observable, catchError, forkJoin, map, of, throwError, timeout } from 'rxjs';
import { recordInteractiveActivity } from './auth.interceptor';
import { ReportsComponent } from './reports.component';
import { GeneralSettingsComponent } from './general-settings.component';
import { AdminArchiveComponent } from './admin-archive.component';
import { TutorialComponent } from './tutorial.component';
import { NotificationsComponent } from './notifications.component';
import { ChangeBufferComponent } from './change-buffer.component';
import { BackupComponent } from './backup.component';
import { SupportComponent } from './support.component';
import { ArchiveAction, ArchiveFieldRule, archiveDraftFor, compatibleSource, inputValue } from './archive-actions';
import { Component, HostListener, NgZone, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { AccountHandoff, ApiService, AuthSession, OtpEnrollment, PasswordResetRequest, SessionDeadlines, TableBackupFile, TableBackupSettings } from './api.service';
import { ArchivedTable, Column, Employee, ManagedTable, PageResult, QueryFilter, TableViewSettings, HistoryRelation, HistoryGroupResult, HistoryItemResult, Workgroup } from './models';
import { columnIdentifier, inputTypeFor, makeConfirmationCode, pageCount } from './helpers';

const NEW_COLUMN = ():Column => ({name:'',dataType:'VARCHAR',isPrimaryKey:false,isAutoIncrement:false,isNullable:true,isUnique:false,defaultValue:null});
const DATA_TYPES = [
  { value:'VARCHAR', label:'Krótki tekst' }, { value:'TEXT', label:'Długi tekst' },
  { value:'CHOICE', label:'Lista rozwijana' },
  { value:'RESOURCE', label:'Link do zasobu' },
  { value:'INTEGER', label:'Liczba całkowita' }, { value:'BIGINT', label:'Duża liczba całkowita' },
  { value:'DECIMAL', label:'Liczba stałoprzecinkowa' }, { value:'DOUBLE PRECISION', label:'Liczba zmiennoprzecinkowa' },
  { value:'BOOLEAN', label:'Tak / Nie' }, { value:'DATE', label:'Data' },
  { value:'TIMESTAMP', label:'Data i godzina' }, { value:'TIME', label:'Godzina' }, { value:'UUID', label:'Identyfikator UUID' }
];
type RecordAttachment={id:string;fileName:string;contentType:string;length:number;createdAt:string;resourceUrl:string|null};
type ResourceListItem={id:string|null;fileName:string;resourceUrl:string|null;length:number};
type HistoryPreview={index:number;loading:boolean;message:string;matches:{value:string;count:number}[]};
type HistoryPathItem={item:HistoryItemResult;tableId:string;tableName:string};
type HistoryTimelineEntry=HistoryPathItem&{relationLabel:string;depth:number;index:number};
type SavedTableView={id:string;name:string;search:string;sort:string;descending:boolean;filters:QueryFilter[];filterLogic:'AND'|'OR';visibleColumns:string[]|null;showOnlyActive:boolean;pageSize:number};
type WorkspaceMode='unavailable'|'dashboard'|'account'|'browse'|'manage'|'employees'|'audit'|'tutorial'|'settings'|'general-settings'|'archive'|'archive-home'|'table-archive'|'settings-home'|'reports'|'notifications'|'notification-settings'|'support'|'support-archive'|'support-settings'|'buffer'|'backups'|'backup-settings'|'backup-retention';
type AccountPanel='overview'|'profile'|'password'|'two-factor'|'display';
type EmployeeProfileField='firstName'|'lastName'|'department'|'position'|'description';
type EmployeeEditBaseline={
  profile:Pick<Employee,EmployeeProfileField|'workgroupId'>;
  tableIds:string[];
  columns:Record<string,string[]>;
  permissions:string[];
};
type EmployeeChange={id:string;label:string;before:string;after:string};
const LEGACY_EMPLOYEE_PERMISSIONS:[string,string][]=[
  ['tables.structure','Pełna edycja struktury tabel'],
  ['archive.documents','Dostęp do archiwum dokumentów']
];
const FLOW_DIALOGS=new Set(['create','structure','column','addColumn','changeType','row','rowReview','rowChangeReview','archive','archiveSummary','employee','history']);
const EMPLOYEE_STEPS=[
  {id:'profile',label:'Profil'},
  {id:'tables',label:'Tabele'},
  {id:'permissions',label:'Uprawnienia'},
  {id:'review',label:'Podsumowanie'}
] as const;
@Component({ selector:'zl-root', standalone:true, imports:[CommonModule,FormsModule,ReportsComponent,GeneralSettingsComponent,AdminArchiveComponent,TutorialComponent,NotificationsComponent,ChangeBufferComponent,BackupComponent,SupportComponent,WorkgroupsComponent], templateUrl:'./app.component.html' })
/** Main workspace shell: coordinates the selected table, current view, dialogs and dashboard state. */
export class AppComponent implements OnInit, OnDestroy {
  private api=inject(ApiService); tables:ManagedTable[]=[]; selected:ManagedTable|null=null; data:PageResult|null=null; page=1; pageSize=25; search=''; sort=''; descending=false; filters:QueryFilter[]=[];
  private alertTimer:ReturnType<typeof setTimeout>|null=null;
  // The workspace loads after the API confirms the current session.
  role=''; identity=''; employeeId=''; dark=appPreferences.getItem('zl-theme')==='dark'; loading=false; error=''; notice=''; modal=''; backupPreviewFile='';
  hiddenModules:string[]=[];
  tutorialModulesReady=false;
  tutorialPermissionsReady=false;
  tutorialTablesReady=false;
  moduleEnabled(key:string){return !this.hiddenModules.includes(key);}
  // Kilka ekranów korzysta z jednego przełącznika Archiwum w menu.
  private moduleForWorkspace(mode:WorkspaceMode){
    return mode==='audit'||mode==='archive-home'||mode==='support-archive'||mode==='table-archive'||(mode==='employees'&&this.employeeSection==='archive')
      ? 'archive' : mode;
  }
  private availableWorkspace():WorkspaceMode{
    for(const {key} of WORKSPACE_MODULES){
      if(!this.moduleEnabled(key))continue;
      if(key==='notifications'&&!this.canAccess('notifications.view'))continue;
      if(key==='reports'&&!this.canExport)continue;
      if(key==='buffer'&&!this.canAccess('records.restore'))continue;
      if(key==='archive'&&!this.isAdmin&&!['archive.documents','archive.documents.preview','archive.documents.download','archive.logs'].some(permission=>this.canAccess(permission)))continue;
      return key==='archive'?'archive-home':key;
    }
    return this.isAdmin?'settings-home':this.supportEnabled?'support':'unavailable';
  }
  private activeWorkspace:WorkspaceMode='dashboard';
  get workspaceMode(){return this.activeWorkspace;}
  set workspaceMode(mode:WorkspaceMode){
    if(!this.moduleEnabled(this.moduleForWorkspace(mode)))return;
    if(isTutorialPreview&&!this.canOpenTutorialWorkspace(mode))return;
    if(this.activeWorkspace==='account'&&mode!=='account')this.clearAccountForms();
    this.activeWorkspace=mode;
  }
  readonly dataTypes=DATA_TYPES; newTable={name:'licenses_custom',description:''}; newColumns:Column[]=[{...NEW_COLUMN(),name:'id',dataType:'BIGINT',isPrimaryKey:true,isAutoIncrement:true,isNullable:false},{...NEW_COLUMN(),name:'license_key',dataType:'TEXT',isNullable:false}];
  tableDraft={id:'',name:'',description:''}; recordEditMode=false;
  filterDrafts:QueryFilter[]=[]; filterLogic:'AND'|'OR'='AND'; createError='';
  sidebarCollapsed=appPreferences.getItem(this.sidebarPreferenceKey())==='true'; tableListCollapsed=appPreferences.getItem('zl-table-list-collapsed')==='true'; tablePickerSearch=''; draggedColumnIndex=-1;
  editingColumn:Column|null=null; changingColumn:Column|null=null; changeTypeDraft=''; newColumnDraft:Column=NEW_COLUMN(); columnDraft={isPrimaryKey:false,isNullable:true,isUnique:false,defaultValue:''};
  editingEmployeeId:string|null=null;
  employeeColumnDraft:Record<string,string[]>={};
  readonly employeeSteps=EMPLOYEE_STEPS;
  readonly employeeProfileFields:{key:EmployeeProfileField;label:string}[]=[
    {key:'firstName',label:'Imię'}, {key:'lastName',label:'Nazwisko'},
    {key:'department',label:'Dział'}, {key:'position',label:'Stanowisko'},
    {key:'description',label:'Opis'}
  ];
  employeeStepIndex=0;
  private employeeEditBaseline:EmployeeEditBaseline|null=null;
  employeeChanges:EmployeeChange[]=[];
  employeeConfirmationCode='';
  employeeConfirmationInput='';
  employeeProfileValidationVisible=false;
  employeeTableSearch='';
  employeeAccountBusy=false;
  employeePage=1;
  readonly employeePageSize=20;
  draft:Record<string,unknown>={}; editingKey:unknown=null; originalRecord:Record<string,unknown>|null=null; pendingRecordChanges:{name:string;before:unknown;after:unknown;type:string}[]=[]; confirmingRecordChanges=false; employees:Employee[]=[]; archivedEmployees:Employee[]=[]; passwordResetRequests:PasswordResetRequest[]=[]; passwordResetRequestHistory:PasswordResetRequest[]=[]; employeeSection:'home'|'users'|'requests'|'archive'='home'; requestSubsection:'active'|'history'='active'; requestDecision:{request:PasswordResetRequest;outcome:'handled'|'rejected'}|null=null; requestDecisionReason=''; employeeSearch=''; tableManagementSearch=''; auditSearch=''; employeeDraft:Partial<Employee>={firstName:'',lastName:'',department:'',position:'',description:'',extraFields:'{}',tableIds:[]}; auditRows:AuditItem[]=[]; activityDays:ActivityDay[]=[]; selectedAuditEvent:AuditItem|null=null; readonly permissionGroups=PERMISSION_GROUPS; currentPermissions:string[]=[]; simulatedAccess:{employee:string;employeeId:string;department:string;note:string;permissions:string[];tables:{tableId:string;tableName:string;total:number;columns:string[];rows:Record<string,unknown>[]}[]}|null=null; simulatingAccess=false;
  recordAttachments:RecordAttachment[]=[]; pendingRecordFiles:File[]=[]; pendingRecordLinks:{name:string;url:string}[]=[]; pendingRecordKey:unknown=null; attachmentPreviewUrl=''; attachmentPreviewName=''; attachmentsLoading=false; attachmentBusy=false; attachmentMessage=''; showResourceLinkForm=false; resourceLinkName=''; resourceLinkUrl='';
  manageSection:'tables'|'archive'='tables'; archiveConfigTableId=''; archiveSettings:ArchiveFieldRule[]=[]; archiveConfigLoading=false; archiveConfigDirty=false; archiveTableSearch='';
  viewSettings:TableViewSettings={activeColumnName:null,activeOnlyByDefault:false,visibleColumns:[],historyRelations:[]}; viewSettingsDraft:TableViewSettings={...this.viewSettings}; viewSettingsTableId=''; viewSettingsDirty=false; visibleColumnSelection:string[]|null=null; showOnlyActive=true; historyPreview:HistoryPreview|null=null; historyView:'tree'|'comparison'='comparison'; historySourceValues:Record<string,unknown>={}; historySourceTableId=''; historyResult:{sourceTable:string;sourceKey:string;groups:HistoryGroupResult[];truncated:boolean;visitedItems:number}|null=null;
  recordContextActivity:AuditItem[]=[]; recordContextAttachments:{id:string;fileName:string;createdAt:string;resourceUrl:string|null}[]=[]; recordContextLoading=false;
  historyError='';
  resourceListItems:ResourceListItem[]=[];
  private personalColumnsSaving=false; private personalColumnsPending:{tableId:string;names:string[]|null}|null=null;
  savedViews:SavedTableView[]=[]; selectedSavedViewId='';
  dashboardCards={tables:true,notifications:true,activity:true}; dashboardActivity:AuditItem[]=[]; dashboardActivityLoading=false; dashboardActivityError='';
  readonly parseArchiveInput = inputValue;
  archiveRulesInUse: ArchiveFieldRule[] = [];
  notificationRecordKey:string|null=null;
  archiveLoadingRow = false;
  archiveSaving = false;
  archiveLoadFailed = false;
  archiveNewBaseline: Record<string, unknown> | null = null;
  archiveStep:'copy'|'current'='copy'; archiveSourceKey=''; archiveDraft:Record<string,unknown>={}; archiveCurrentDraft:Record<string,unknown>={}; archiveOriginalDraft:Record<string,unknown>={}; archiveQueue:{newBaseline:Record<string,unknown>;rules:ArchiveFieldRule[];key:string;archivedValues:Record<string,unknown>;newValues:Record<string,unknown>;originalValues:Record<string,unknown>}[]=[]; archiveEditIndex:number|null=null; archiveTableId:string|null=null;
  timezoneId='Europe/Warsaw';
  sessionLoading=true;
  loggedIn=false;
  supportEnabled=false;
  passwordResetRequestsEnabled=true;
  employeeArchiveEnabled=true;
  supportUnreadCount=0;
  updateSupportUnreadCount(count:number){this.supportUnreadCount=count;}
  authBusy=false;
  authError='';
  loginName='';
  loginSecret='';
  loginNewPassword='';
  loginConfirmPassword='';
  recoveryMode=false;
  recoveryHelp=false;
  passwordResetBusy=false;
  passwordResetMessage='';
  newPasswordRequired=false;
  otpRequired=false;
  otpCode='';
  otpEnrollmentKey='';
  otpEnrollmentQr:string|null=null;
  recoveryCodes:string[]=[];
  accountHandoff:AccountHandoff|null=null;
  readonly accessUrl=window.location.origin;
  tableTools:ManagedTable|null=null;
  tableToolsMode:'copy'|'backup'='copy';
  tableCopyName='';
  tableCopyRows=false;
  tableToolBusy=false;
  tableToolsError='';
  tableToolsNotice='';
  tableBackupDraft:TableBackupSettings|null=null;
  tableBackupFiles:TableBackupFile[]=[];

  accountLogin='';
  accountAlias='';
  accountAliasDraft='';
  accountAliasBusy=false;
  accountPanel:AccountPanel='overview';
  actionDisplay:'labels'|'icons'='labels';
  booleanDisplay:'symbols'|'labels'|'technical'='labels';
  readonly booleanDisplayOptions=[
    {value:'labels',label:'Polskie etykiety',yes:'Tak',no:'Nie'},
    {value:'symbols',label:'Symbole',yes:'✓',no:'✕'},
    {value:'technical',label:'Wartości logiczne',yes:'true',no:'false'}
  ] as const;
  accountBusy=false;
  accountError='';
  currentPassword='';
  newPassword='';
  confirmNewPassword='';
  accountOtp='';
  sessionPolicyOpen=false;
  sessionPolicyBusy=false;
  sessionPolicyError='';
  sessionPolicyMinutes:number|null=null;
  sessionPolicyRequireOtp=false;
  otpEnabled=false;
  otpEnforced=false;
  twoFactorMode:'enable'|'disable'|null=null;
  twoFactorPassword='';
  twoFactorCode='';
  twoFactorError='';
  twoFactorBusy=false;
  twoFactorEnrollment:OtpEnrollment|null=null;
  private readonly zone=inject(NgZone);
  private pointerSampleAt=0;
  private readonly trackPointer=(event:PointerEvent)=>{
    const now=performance.now();
    if(!event.isTrusted||!this.loggedIn||document.visibilityState!=='visible'||now-this.pointerSampleAt<2000)return;
    this.pointerSampleAt=now;
    this.activityPending=true;
    recordInteractiveActivity();
  };
  private idleDeadline=0;
  private sessionDeadline=0;
  private sessionTimer:number|undefined;
  private supportUnreadTimer:number|undefined;
  private activityPending=false;
  private sessionCheckBusy=false;
  private sessionGeneration=0;
  private lastSessionCheck=0;
  signingOut=false;

  get sessionIdleExpiry(){
    return new Date(Date.now()+Math.max(0,Math.min(this.idleDeadline,this.sessionDeadline)-performance.now()));
  }

  ngOnDestroy(){
    if(this.sessionTimer!==undefined)window.clearInterval(this.sessionTimer);
    if(this.supportUnreadTimer!==undefined)window.clearInterval(this.supportUnreadTimer);
    document.removeEventListener('pointermove',this.trackPointer);
  }

  @HostListener('document:pointerdown',['$event'])
  @HostListener('document:keydown',['$event'])
  @HostListener('document:wheel',['$event'])
  @HostListener('document:input',['$event'])
  noteSessionActivity(event:Event){
    if(!this.loggedIn||!event.isTrusted||document.visibilityState!=='visible')return;
    this.activityPending=true;
    recordInteractiveActivity();
    this.checkSession();
  }

  @HostListener('document:keydown.escape',['$event'])
  closeActiveDialog(event:KeyboardEvent){
    const dialog=this.topmostDialog();
    if(!dialog)return;
    event.preventDefault();
    event.stopPropagation();
    if(dialog.hasAttribute('data-app-modal')&&this.modal){
      if(this.employeeDialogBusy)return;
      if(this.modal==='archive')this.cancelArchiveOperation();
      else if(this.modal==='rowChangeReview')this.modal='row';
      else this.modal='';
      return;
    }
    const close=dialog.querySelector('.close-dialog, .btn-close, [aria-label*="Zamknij"], [aria-label*="Anuluj"]') as HTMLButtonElement|null;
    if(close){if(!close.disabled)close.click();return;}
    (dialog.closest('.modal-backdrop-custom, .buffer-confirm-backdrop, .backup-confirm-backdrop, .support-decision-backdrop, .generated-pdf-backdrop, .pdf-preview-backdrop, .notice-editor-backdrop') as HTMLElement|null)?.click();
  }

  @HostListener('document:keydown.enter',['$event'])
  advanceDialogWithEnter(event:KeyboardEvent){
    const target=event.target;
    if(!(target instanceof HTMLElement)||target instanceof HTMLTextAreaElement||target.isContentEditable||target.closest('button,a,[contenteditable="true"]'))return;
    const dialog=this.topmostDialog();
    if(!dialog)return;
    const next=Array.from(dialog.querySelectorAll<HTMLButtonElement>('button:not(:disabled)'))
      .find(button=>button.textContent?.trim().replace(/\s+/g,' ').toLocaleLowerCase('pl-PL')==='dalej');
    const form=target.closest('form');
    const action=next||(!form?dialog.querySelector('button.btn-primary:not(:disabled), button.btn-success:not(:disabled), button.btn-danger:not(:disabled)') as HTMLButtonElement|null:null);
    if(!action)return;
    event.preventDefault();
    action.click();
  }

  private topmostDialog():HTMLElement|null{
    const layerSelector='.modal-backdrop-custom, .buffer-confirm-backdrop, .backup-confirm-backdrop, .support-decision-backdrop, .generated-pdf-backdrop, .pdf-preview-backdrop, .notice-editor-backdrop';
    return Array.from(document.querySelectorAll<HTMLElement>('[role="dialog"][aria-modal="true"]'))
      .filter(dialog=>dialog.getClientRects().length>0)
      .sort((left,right)=>{
        const leftLayer=left.closest(layerSelector) as HTMLElement|null;
        const rightLayer=right.closest(layerSelector) as HTMLElement|null;
        return (Number.parseInt(getComputedStyle(leftLayer||left).zIndex,10)||0)-(Number.parseInt(getComputedStyle(rightLayer||right).zIndex,10)||0);
      }).at(-1)||null;
  }

  @HostListener('document:visibilitychange')
  onSessionVisibilityChange(){
    if(document.visibilityState==='visible')this.checkSession(true);
  }

  private setSessionDeadlines(session:SessionDeadlines){
    const serverNow=Date.parse(session.serverNow);
    const now=performance.now();
    this.idleDeadline=now+Date.parse(session.idleExpiresAt)-serverNow;
    this.sessionDeadline=now+Date.parse(session.expiresAt)-serverNow;
    this.otpEnabled=session.otpEnabled;
    this.otpEnforced=session.requireOtp;
  }

  private checkSession(force=false){
    if(!this.loggedIn||this.signingOut||this.accountBusy||this.twoFactorBusy||this.sessionCheckBusy||document.visibilityState!=='visible')return;
    const now=performance.now();
    const expiredLocally=now>=Math.min(this.idleDeadline,this.sessionDeadline);
    const activityNearExpiry=this.activityPending&&this.idleDeadline-now<=30_000;
    if(!expiredLocally&&!activityNearExpiry&&!force&&now-this.lastSessionCheck<(this.activityPending?15_000:30_000))return;
    this.lastSessionCheck=now;
    this.sessionCheckBusy=true;
    const active=this.activityPending;
    this.activityPending=false;
    // Ignore responses from a session that changed while the request was in flight.
    const generation=this.sessionGeneration;
    const request:Observable<SessionDeadlines>=active?this.api.markActive():this.api.session();
    request.pipe(
      timeout(10_000),
      catchError(error=>active&&error.status===401
        ? this.api.session().pipe(timeout(10_000))
        : throwError(()=>error))
    ).subscribe({
      next:session=>{
        if(generation!==this.sessionGeneration)return;
        this.sessionCheckBusy=false;
        this.setSessionDeadlines(session);
        if(!this.isAdmin&&(this.workspaceMode==='dashboard'||this.workspaceMode==='browse'))this.loadTables(true);
      },
      error:error=>{
        if(generation!==this.sessionGeneration)return;
        this.sessionCheckBusy=false;
        if(error.status===401)this.leaveSession('expired');
        else this.activityPending||=active;
      }
    });
  }

  private invalidateSessionCheck(){
    this.sessionGeneration++;
    this.sessionCheckBusy=false;
  }

  private acceptReplacementSession(session:AuthSession){
    this.setSessionDeadlines(session);
    this.activityPending=false;
    this.lastSessionCheck=performance.now();
  }

  private leaveSession(reason:'expired'|'logout'){
    this.signingOut=true;
    this.accountHandoff=null;
    this.recoveryCodes=[];
    const target=new URL(window.location.pathname,window.location.origin);
    if(reason!=='logout')target.searchParams.set('session',reason);
    window.location.replace(target.toString());
  }

  get accountActionBusy(){return this.accountBusy||this.accountAliasBusy||this.twoFactorBusy;}

  closeAccountMenuOutside(event:MouseEvent, menu:HTMLDetailsElement){
    if(menu.open&&event.target instanceof Node&&!menu.contains(event.target))menu.open=false;
  }

  openAccount(panel:AccountPanel='overview'){
    if(!this.moduleEnabled('account')||this.accountActionBusy||(this.workspaceMode==='account'&&this.accountPanel===panel))return;
    this.workspaceMode='account';
    this.modal='';
    this.accountPanel=panel;
    this.clearAccountForms();
    if(panel==='two-factor'&&!this.otpEnabled)this.openTwoFactor('enable');
  }

  private clearAccountForms(){
    this.accountError='';
    this.accountAliasDraft=this.accountAlias;
    this.resetAccountPasswordDraft();
    this.closeTwoFactor();
  }

  saveAccountAlias(){
    const alias=this.accountAliasDraft.trim();
    if(this.accountAliasBusy||alias===this.accountAlias)return;
    this.accountAliasBusy=true;
    this.accountError='';
    this.api.saveAccountAlias(alias).subscribe({
      next:profile=>{
        this.accountAlias=profile.alias||'';
        this.accountAliasDraft=this.accountAlias;
        this.accountAliasBusy=false;
        this.ok(this.accountAlias?'Zapisano alias.':'Usunięto alias.');
      },
      error:error=>{
        this.accountAliasBusy=false;
        if(error.status===401){this.leaveSession('expired');return;}
        this.accountError=this.requestMessage(error,'Nie udało się zapisać aliasu.');
      }
    });
  }

  private booleanPreferenceKey(){return `zl-boolean-display:${this.employeeId||this.accountLogin}`;}

  private loadDisplayPreferences(){
    const value=appPreferences.getItem(this.booleanPreferenceKey());
    this.setActionDisplay(appPreferences.getItem(`zl-action-display:${this.employeeId||this.accountLogin}`)==='icons'?'icons':'labels');
    this.booleanDisplay=value==='symbols'||value==='technical'?value:'labels';
  }

  setActionDisplay(value:'labels'|'icons'){
    this.actionDisplay=value;
    document.documentElement.dataset['actionDisplay']=value;
    appPreferences.setItem(`zl-action-display:${this.employeeId||this.accountLogin}`,value);
  }

  setBooleanDisplay(value:'symbols'|'labels'|'technical'){
    if(value!=='symbols'&&value!=='labels'&&value!=='technical')return;
    this.booleanDisplay=value;
    appPreferences.setItem(this.booleanPreferenceKey(),value);
  }

  booleanLabel(value:boolean){
    if(this.booleanDisplay==='symbols')return value?'✓':'✕';
    if(this.booleanDisplay==='technical')return String(value);
    return value?'Tak':'Nie';
  }

  booleanValue(value:unknown,type:string):boolean|null{
    if(typeof value==='boolean')return value;
    if(type!=='BOOLEAN')return null;
    if(value==='true')return true;
    if(value==='false')return false;
    return null;
  }

  booleanSymbolClass(value:unknown,type:string){
    if(this.booleanDisplay!=='symbols')return '';
    const state=this.booleanValue(value,type);
    return state===null?'':state?'value-boolean-yes':'value-boolean-no';
  }

  private resetAccountPasswordDraft(){
    this.currentPassword=this.newPassword=this.confirmNewPassword=this.accountOtp='';
  }

  savePassword(){
    if(this.accountBusy||this.accountPanel!=='password')return;
    this.accountError='';
    if(this.newPassword!==this.confirmNewPassword){
      this.accountError='Podane hasła nie są takie same.';
      return;
    }
    this.accountBusy=true;
    this.invalidateSessionCheck();
    this.api.changePassword(this.currentPassword,this.newPassword,this.otpEnabled?this.accountOtp:null).subscribe({
      next:session=>{
        this.acceptReplacementSession(session);
        this.accountBusy=false;
        this.resetAccountPasswordDraft();
        this.ok('Zmieniono hasło. Pozostałe sesje zostały zakończone.');
      },
      error:error=>{
        this.accountBusy=false;
        if(error.status===401){this.leaveSession('expired');return;}
        this.accountError=this.requestMessage(error,'Nie udało się zmienić hasła.');
      }
    });
  }

  openSessionPolicy(){
    this.sessionPolicyOpen=true;
    this.sessionPolicyBusy=true;
    this.sessionPolicyError='';
    this.sessionPolicyMinutes=null;
    this.api.sessionPolicy().subscribe({
      next:policy=>{this.sessionPolicyMinutes=policy.idleMinutes;this.sessionPolicyRequireOtp=policy.requireOtp;this.sessionPolicyBusy=false;},
      error:error=>{
        this.sessionPolicyBusy=false;
        this.showSessionPolicyError(error,'Nie udało się odczytać ustawień.');
      }
    });
  }

  saveSessionPolicy(){
    const minutes=this.sessionPolicyMinutes;
    if(this.sessionPolicyBusy||minutes===null)return;
    if(!Number.isInteger(minutes)||minutes<1||minutes>60){
      this.sessionPolicyError='Wpisz pełną liczbę minut od 1 do 60.';
      return;
    }
    this.sessionPolicyBusy=true;
    this.sessionPolicyError='';
    this.api.saveSessionPolicy(minutes,this.sessionPolicyRequireOtp).subscribe({
      next:()=>{
        this.sessionPolicyOpen=false;
        this.sessionPolicyBusy=false;
        this.ok('Zapisano limit bezczynności.');
        this.checkSession(true);
      },
      error:error=>{
        this.sessionPolicyBusy=false;
        this.showSessionPolicyError(error,'Nie udało się zapisać limitu.');
      }
    });
  }

  private showSessionPolicyError(error:HttpErrorResponse,fallback:string){
    if(error.status===401){
      this.sessionPolicyError='Sesja nie jest już aktywna. Zaloguj się ponownie.';
      this.checkSession(true);
    }else if(error.status===403){
      this.sessionPolicyError='Tylko administrator może zmieniać ustawienia sesji.';
    }else this.sessionPolicyError=this.requestMessage(error,fallback);
  }

  openTwoFactor(mode:'enable'|'disable'){
    this.resetAccountPasswordDraft();
    this.accountError='';
    this.twoFactorMode=mode;
    this.twoFactorError=this.twoFactorPassword=this.twoFactorCode='';
    this.twoFactorEnrollment=null;
  }

  closeTwoFactor(){
    this.twoFactorMode=null;
    this.twoFactorError=this.twoFactorPassword=this.twoFactorCode='';
    this.twoFactorEnrollment=null;
  }

  get twoFactorCanSubmit(){
    return !!this.twoFactorPassword
      && (this.twoFactorMode==='enable'&&!this.twoFactorEnrollment||/^\d{6}$/.test(this.twoFactorCode));
  }

  submitTwoFactor(){
    const mode=this.twoFactorMode;
    if(!mode||this.twoFactorBusy||!this.twoFactorCanSubmit)return;
    this.twoFactorBusy=true;
    this.twoFactorError='';
    const onError=(error:HttpErrorResponse)=>{
      this.twoFactorBusy=false;
      if(error.status===401){this.leaveSession('expired');return;}
      if(!this.twoFactorMode)return;
      if(error.status===409&&error.error?.code==='OTP_SETUP_EXPIRED'){
        this.twoFactorEnrollment=null;
        this.twoFactorCode='';
      }
      this.twoFactorError=this.requestMessage(error,'Nie udało się zmienić ustawień 2FA.');
    };
    if(mode==='enable'&&!this.twoFactorEnrollment){
      this.api.startTwoFactor(this.twoFactorPassword).subscribe({
        next:enrollment=>{
          this.twoFactorBusy=false;
          if(!this.twoFactorMode)return;
          this.twoFactorEnrollment=enrollment;
          requestAnimationFrame(()=>document.getElementById('account-otp-confirmation')?.focus());
        },
        error:onError
      });
      return;
    }
    this.invalidateSessionCheck();
    this.api.changeTwoFactor(mode,this.twoFactorPassword,this.twoFactorCode).subscribe({
      next:session=>{
        this.acceptReplacementSession(session);
        this.twoFactorBusy=false;
        this.closeTwoFactor();
        this.ok(session.otpEnabled?'Włączono 2FA.':'Wyłączono 2FA.');
      },
      error:onError
    });
  }

  ngOnInit(){
    this.setTheme();
    this.zone.runOutsideAngular(()=>document.addEventListener('pointermove',this.trackPointer,{passive:true}));
    const reason=new URLSearchParams(window.location.search).get('session');
    if(reason==='expired')this.authError='Sesja wygasła. Zaloguj się ponownie.';
    this.api.session().subscribe({
      next:session=>this.applySession(session),
      error:error=>{
        this.sessionLoading=false;
        if(error.status!==401)this.authError='Nie udało się połączyć z usługą logowania.';
      }
    });
  }

  private applySession(session:AuthSession){
    this.role=session.role;
    this.identity=session.name;
    this.employeeId=session.employeeId||'';
    this.accountLogin=session.login;
    this.accountAlias=session.alias||'';
    this.loadDisplayPreferences();
    this.setSessionDeadlines(session);
    this.lastSessionCheck=performance.now();
    if(this.sessionTimer===undefined)this.sessionTimer=window.setInterval(()=>this.checkSession(),5_000);
    this.recoveryCodes=session.recoveryCodes||[];
    this.loggedIn=true;
    this.sessionLoading=false;
    this.sidebarCollapsed=appPreferences.getItem(this.sidebarPreferenceKey())==='true';
    const previewFile=new URLSearchParams(window.location.search).get('backupPreview');
    if(previewFile){this.backupPreviewFile=previewFile;this.workspaceMode='backups';}
    this.loadDashboardPreferences();
    if(session.role==='Admin'){this.loadPasswordResetRequests();this.refreshSupportUnreadCount();if(this.supportUnreadTimer===undefined)this.supportUnreadTimer=window.setInterval(()=>this.refreshSupportUnreadCount(),15_000);}
    this.refreshModuleSettings();
    this.api.generalSettings().subscribe({next:settings=>this.timezoneId=settings.timeZoneId,error:()=>{}});
    this.loadCurrentAccess();
    this.loadTables();
    if(isTutorialPreview)this.openTutorialWorkspace();
  }

  private refreshSupportUnreadCount(){if(this.role!=='Admin')return;this.api.supportUnreadCount().subscribe({next:value=>this.supportUnreadCount=value.count,error:()=>{}});}

  // Menu i wejście z adresu ramki przechodzą przez tę samą kontrolę ekranu.
  private canOpenTutorialWorkspace(mode:WorkspaceMode):boolean{
    if(mode==='support'||mode==='support-archive')return this.supportEnabled&&(mode==='support'||this.isAdmin);
    if(this.isAdmin)return true;
    switch(mode){
      case 'dashboard': case 'browse': case 'account': case 'unavailable': return true;
      case 'notifications': return this.canAccess('notifications.view');
      case 'reports': return this.canExport;
      case 'audit': return this.canAccess('archive.logs');
      case 'buffer': return this.canAccess('records.restore');
      case 'backups': return ['backups.preview','backups.download','backups.restore.upload','backups.restore.saved'].some(permission=>this.canAccess(permission));
      case 'archive': case 'archive-home':
        return ['archive.documents','archive.documents.preview','archive.documents.download','archive.logs'].some(permission=>this.canAccess(permission));
      default: return false;
    }
  }

  readonly isTutorialPreview=isTutorialPreview;

  // Ramka otwiera właściwy ekran na podstawie kroku wybranego w samouczku.
  private openTutorialWorkspace(){
    switch(tutorialPreviewView){
      case 'browse': this.showBrowse(); break;
      case 'edit': this.showBrowse(); this.recordEditMode=this.canAccess('records.edit'); break;
      case 'account': this.openAccount(); break;
      case 'account-display': this.openAccount('display'); break;
      case 'workgroups': this.showSettingsHome(); this.openSettingsCategory('workgroups'); break;
      case 'modules': this.showSettingsHome(); this.openSettingsCategory('contact'); break;
      case 'support': this.workspaceMode='support'; break;
      case 'employees': this.showEmployees(); break;
      case 'employee-directory': this.showEmployees('users'); break;
      case 'settings': this.showSettingsHome(); break;
      case 'manage': this.showTableManagement(); break;
      case 'manage-archive': this.showArchiveManagement(); break;
      case 'notifications': this.workspaceMode='notifications'; break;
      case 'notification-settings': this.showNotificationSettings(); break;
      case 'reports': this.workspaceMode='reports'; break;
      case 'group-export': if(this.isAdmin)this.workspaceMode='reports'; break;
      case 'archive': this.showAdminArchive(); break;
      case 'table-archive': this.showTableArchive(); break;
      case 'audit': this.showAudit(); break;
      case 'unavailable': this.workspaceMode='unavailable'; break;
      case 'dashboard': this.showDashboard(); break;
    }
    const track=(event:Event)=>{
      const target=event.target instanceof Element?event.target.closest<HTMLElement>('[data-tutorial-target]'):null;
      if(!target)return;
      if(target instanceof HTMLSelectElement&&event.type!=='change')return;
      if(target instanceof HTMLInputElement&&event.type!=='change')return;
      if(target.dataset['tutorialTarget'])sendTutorialAction(target.dataset['tutorialTarget']);
    };
    document.addEventListener('click',track);
    document.addEventListener('change',track);
  }

  changeLoginMode(){
    this.recoveryMode=!this.recoveryMode;
    this.recoveryHelp=false;
    this.newPasswordRequired=this.otpRequired=false;
    this.otpCode=this.otpEnrollmentKey='';
    this.otpEnrollmentQr=null;
    this.loginSecret=this.loginNewPassword=this.loginConfirmPassword=this.authError='';
  }

  openRecoveryHelp(){this.recoveryHelp=true;this.recoveryMode=false;this.passwordResetMessage='';this.authError='';
    this.api.passwordResetStatus().subscribe({next:value=>this.passwordResetRequestsEnabled=value.enabled,error:()=>{}});
  }
  useRecoveryCode(){this.recoveryHelp=false;this.recoveryMode=true;this.passwordResetMessage='';this.loginSecret='';}
  setOtpCode(value:string){this.otpCode=(value||'').replace(/\D/g,'').slice(0,6);}
  requestPasswordReset(){
    if(this.passwordResetBusy)return;
    if(!this.loginName.trim()){this.authError='Wpisz login, aby wysłać prośbę.';document.querySelector<HTMLInputElement>('input[name="login"]')?.focus();return;}
    this.passwordResetBusy=true;this.passwordResetMessage='';this.authError='';
    this.api.requestPasswordReset(this.loginName.trim()).subscribe({
      next:result=>{this.passwordResetBusy=false;this.passwordResetMessage=result.message;},
      error:error=>{this.passwordResetBusy=false;this.authError=error.status===429?'Zgłoszenie można wysłać ponownie później.':'Nie udało się wysłać prośby. Spróbuj ponownie później.';}
    });
  }

  signIn(){
    if(this.authBusy||this.recoveryHelp)return;
    if(!window.isSecureContext){this.authError='Logowanie wymaga bezpiecznego połączenia HTTPS.';return;}
    this.authError='';
    if(this.newPasswordRequired&&this.loginNewPassword!==this.loginConfirmPassword){
      this.authError='Podane hasła nie są takie same.';
      return;
    }
    this.authBusy=true;
    this.api.signIn(this.loginName,this.loginSecret,this.newPasswordRequired?this.loginNewPassword:null,this.recoveryMode,this.otpRequired?this.otpCode:null).subscribe({
      next:result=>{
        this.authBusy=false;
        if('requiresNewPassword' in result){
          this.newPasswordRequired=result.requiresNewPassword;
          this.otpRequired=result.requiresOtp;
          this.otpEnrollmentKey=result.enrollmentKey||'';
          this.otpEnrollmentQr=result.qrImage||null;
          return;
        }
        this.loginSecret=this.loginNewPassword=this.loginConfirmPassword='';
        this.newPasswordRequired=this.recoveryMode=this.otpRequired=false;
        this.otpCode=this.otpEnrollmentKey='';
        this.otpEnrollmentQr=null;
        // A successful password response alone does not prove the browser stored the cookie.
        this.authBusy=true;
        this.api.session().pipe(timeout(10_000)).subscribe({
          next:session=>{
            this.authBusy=false;
            this.applySession({...session,recoveryCodes:result.recoveryCodes});
          },
          error:error=>{
            this.authBusy=false;
            this.recoveryCodes=result.recoveryCodes||[];
            this.authError=error.status===401
              ? 'Przeglądarka nie przekazała ciasteczka sesji. Lokalnie otwórz aplikację pod http://localhost:4200. Na serwerze użyj adresu HTTPS.'
              : 'Nie udało się potwierdzić sesji. Sprawdź połączenie i spróbuj ponownie.';
          }
        });
      },
      error:error=>{
        this.authBusy=false;
        this.authError=error.status===429?'Zbyt wiele prób. Spróbuj ponownie za chwilę.':error.error?.message||'Logowanie nie powiodło się.';
      }
    });
  }

  logout(){
    if(this.signingOut||this.accountActionBusy)return;
    this.signingOut=true;
    this.api.logout().subscribe({
      next:()=>this.leaveSession('logout'),
      error:error=>{
        if(error.status===401){this.leaveSession('logout');return;}
        this.signingOut=false;
        this.fail(error);
      }
    });
  }

  resetEmployeeCredentials(employee:Employee,resetOtp=false){
    if(this.employeeAccountBusy)return;
    if(resetOtp&&!confirm('Potwierdź tożsamość pracownika przed usunięciem jego 2FA. Kontynuować?'))return;
    if(!confirm('Wydać nowe hasło tymczasowe? Dotychczasowe sesje i kody odzyskiwania przestaną działać.'))return;
    this.employeeAccountBusy=true;
    this.api.resetEmployeeCredentials(employee.id,resetOtp).subscribe({
      next:handoff=>{
        this.employeeAccountBusy=false;
        this.accountHandoff=handoff;
        this.loadEmployees();
      },
      error:error=>this.failEmployeeAction(error)
    });
  }

  renewEmployeeRecovery(employee:Employee){
    if(this.employeeAccountBusy)return;
    if(!confirm('Unieważnić dotychczasowe kody odzyskiwania tego użytkownika?'))return;
    this.employeeAccountBusy=true;
    this.api.renewEmployeeRecovery(employee.id).subscribe({
      next:()=>{
        this.employeeAccountBusy=false;
        this.ok('Użytkownik otrzyma nowe kody po zalogowaniu.');
      },
      error:error=>this.failEmployeeAction(error)
    });
  }

  printAccessDocument(){window.print();}

  openTableTools(table:ManagedTable,mode:'copy'|'backup'){
    this.tableTools=table;
    this.tableToolsMode=mode;
    this.tableToolsError=this.tableToolsNotice='';
    this.tableCopyName=table.name.slice(0,57)+'_kopia';
    this.tableCopyRows=false;
    this.tableBackupDraft=null;
    this.tableBackupFiles=[];
    if(mode==='backup'){
      this.api.tableBackupSettings(table.id).subscribe({
        next:settings=>{if(this.tableTools?.id===table.id)this.tableBackupDraft=settings;},
        error:error=>this.tableToolsError=this.requestMessage(error,'Nie udało się odczytać harmonogramu.')
      });
      this.loadTableBackups(table.id);
    }
  }

  private loadTableBackups(id:string){
    this.api.tableBackups(id).subscribe({
      next:files=>{if(this.tableTools?.id===id)this.tableBackupFiles=files;},
      error:error=>this.tableToolsError=this.requestMessage(error,'Nie udało się odczytać kopii.')
    });
  }

  submitTableTool(action:'copy'|'schedule'|'backup'){
    const table=this.tableTools;
    if(!table||this.tableToolBusy)return;
    if(action==='schedule'&&!this.tableBackupDraft)return;
    const request:Observable<unknown>=action==='copy'
      ? this.api.copyTable(table.id,this.tableCopyName.trim(),this.tableCopyRows)
      : action==='schedule'
        ? this.api.saveTableBackupSettings(table.id,this.tableBackupDraft!)
        : this.api.createTableBackup(table.id);
    this.tableToolBusy=true;
    this.tableToolsError=this.tableToolsNotice='';
    request.subscribe({
      next:()=>{
        this.tableToolBusy=false;
        if(action==='copy'){this.tableTools=null;this.loadTables();this.ok('Utworzono kopię tabeli.');return;}
        this.tableToolsNotice=action==='schedule'?'Zapisano harmonogram.':'Utworzono kopię zapasową tabeli.';
        this.loadTableBackups(table.id);
      },
      error:error=>{
        this.tableToolBusy=false;
        this.tableToolsError=this.requestMessage(error,'Nie udało się wykonać operacji na tabeli.');
      }
    });
  }

  tableBackupLink(tableId:string,fileName:string){return this.api.tableBackupUrl(tableId,fileName);}
  get isAdmin(){return this.role==='Admin';} get pageCount(){return pageCount(this.data?.total||0,this.pageSize);} get recordFormColumns(){return this.selected?.columns.filter(column=>column.dataType!=='RESOURCE')||[];}
  canAccess(permission:string){return this.isAdmin||this.currentPermissions.includes(permission);}
  canManageTableStructure(permission:string){return this.isAdmin||this.currentPermissions.includes('tables.structure')||this.currentPermissions.includes(permission);}
  get canViewTableStructure(){return this.isAdmin||this.canAccess('tables.structure')||['tables.columns.add','tables.columns.delete','tables.columns.reorder','tables.columns.rename','tables.columns.type','tables.columns.properties'].some(permission=>this.canAccess(permission));}
  get canExport(){return ['export.csv','export.pdf','export.expert','archive.logs'].some(permission=>this.canAccess(permission));}
  loadCurrentAccess(){if(this.isAdmin){this.currentPermissions=[];this.tutorialPermissionsReady=true;this.loadDashboardActivity();return;}this.api.currentAccess().subscribe({next:value=>{this.currentPermissions=value.permissions||[];this.tutorialPermissionsReady=true;this.ensureAvailableWorkspace();this.loadDashboardActivity();if(this.workspaceMode==='reports'&&!this.canExport||this.workspaceMode==='notifications'&&!this.canAccess('notifications.view')||this.workspaceMode==='audit'&&!this.canAccess('archive.logs')||this.workspaceMode==='archive'&&!this.canAccess('archive.documents.preview')&&!this.canAccess('archive.documents.download')&&!this.canAccess('archive.documents')&&!this.canAccess('archive.logs'))this.showBrowse();},error:()=>{this.currentPermissions=[];this.dashboardActivity=[];}});}
  private get employeePermissionIds():string[]{
    try{
      const ids:unknown=JSON.parse(this.employeeDraft.permissionsJson||'[]');
      return Array.isArray(ids)?ids.filter((id):id is string=>typeof id==='string'):[];
    }catch{return [];}
  }
  permissionEnabled(permission:string){return this.employeePermissionIds.includes(permission);}
  setPermission(permission:string,enabled:boolean){const values=this.employeePermissionIds;this.employeeDraft.permissionsJson=JSON.stringify(enabled?[...new Set([...values,permission])]:values.filter(value=>value!==permission));}
  employeePermissionCount(keys:[string,string][]){return keys.filter(([key])=>this.permissionEnabled(key)).length;}
  permissionLabel(permission:string){return PERMISSION_GROUPS.flatMap(group=>group.keys).find(([key])=>key===permission)?.[1]||permission;}
  setPermissionGroup(keys:[string,string][],enabled:boolean){keys.forEach(([key])=>this.setPermission(key,enabled));if(!enabled){if(keys.some(([key])=>key.startsWith('tables.columns.')))this.setPermission('tables.structure',false);if(keys.some(([key])=>key.startsWith('archive.documents.')))this.setPermission('archive.documents',false);}}
  setTheme(){document.documentElement.setAttribute('data-bs-theme',this.dark?'dark':'light');appPreferences.setItem('zl-theme',this.dark?'dark':'light');}
  selectTheme(dark:boolean){this.dark=dark;this.setTheme();}
  private sidebarPreferenceKey(){return `zl-sidebar-collapsed:${this.employeeId||`${this.role}:${this.identity}`}`;}
  toggleSidebar(){this.sidebarCollapsed=!this.sidebarCollapsed;appPreferences.setItem(this.sidebarPreferenceKey(),String(this.sidebarCollapsed));}
  toggleTableList(){this.tableListCollapsed=!this.tableListCollapsed;appPreferences.setItem('zl-table-list-collapsed',String(this.tableListCollapsed));}
  private tableListRequest=0;
  private tableListPending=false;
  private tableRowsRequest=0;

  loadTables(background=false){
    if(background&&this.tableListPending)return;
    if(!background)this.error='';
    this.tableListPending=true;
    const request=++this.tableListRequest;
    this.api.tables().subscribe({
      next:tables=>{
        if(request!==this.tableListRequest)return;
        this.tableListPending=false;
        const previous=this.selected;
        const selected=tables.find(table=>table.id===previous?.id)??null;
        this.tables=tables;
        this.tutorialTablesReady=true;
        this.selected=selected;
        if(!selected){
          this.tableRowsRequest++;
          this.loading=false;
          this.data=null;
          this.filters=[];
          this.filterDrafts=[];
          if(tables.length)this.selectTable(tables[0]);
        }else if(!this.isAdmin&&previous&&
          (previous.columns.length!==selected.columns.length||previous.columns.some((column,index)=>column.name!==selected.columns[index]?.name))){
          // Zmiana dostępnych kolumn wymaga również odświeżenia widoku i danych.
          this.tableRowsRequest++;
          this.data=null;
          this.selectTable(selected);
        }
      },
      error:error=>{
        if(request!==this.tableListRequest)return;
        this.tableListPending=false;
        if(!background)this.fail(error);
      }
    });
  }
  selectTable(table:ManagedTable,preserveNotificationRecord=false){if(!preserveNotificationRecord)this.notificationRecordKey=null;this.selected=table;this.page=1;this.filters=[];this.filterDrafts=[];this.sort='';this.descending=false;this.search='';this.selectedSavedViewId='';this.loadSavedViews(table.id);this.visibleColumnSelection=null;this.viewSettings={activeColumnName:null,activeOnlyByDefault:false,visibleColumns:table.columns.map(column=>column.name),historyRelations:[]};this.showOnlyActive=false;this.api.viewSettings(table.id).subscribe({next:settings=>{if(this.selected?.id!==table.id)return;this.viewSettings=settings;this.visibleColumnSelection=this.isAdmin?null:settings.personalVisibleColumns??null;this.showOnlyActive=settings.activeOnlyByDefault;this.loadRows();},error:()=>this.loadRows()});}
  private restoredTableId:string|null=null;
  refreshRestoredTable(tableId:string){if(this.selected?.id===tableId)this.restoredTableId=tableId;}
  showBrowse(){
    this.workspaceMode='browse';
    // Uprawnienia mógł zmienić administrator po zalogowaniu użytkownika.
    if(!this.isAdmin)this.loadTables();
    if(this.restoredTableId&&this.selected?.id===this.restoredTableId){
      this.restoredTableId=null;
      this.loadRows();
    }
  }
  showDashboard(){this.workspaceMode='dashboard';this.modal='';if(!this.isAdmin)this.loadTables();this.loadDashboardActivity();}
  showTutorial(){
    // Konto mogło dostać inne uprawnienia od czasu zalogowania. Ramka poczeka na aktualny stan.
    this.tutorialModulesReady=false;
    this.tutorialPermissionsReady=false;
    this.tutorialTablesReady=false;
    this.workspaceMode='tutorial';
    this.modal='';
    this.refreshModuleSettings();
    this.loadCurrentAccess();
    this.loadTables();
  }
  private dashboardPreferenceKey(){return `zl-dashboard-cards:${this.role}:${this.employeeId||this.identity}`;}
  loadDashboardPreferences(){try{this.dashboardCards={tables:true,notifications:true,activity:true,...JSON.parse(appPreferences.getItem(this.dashboardPreferenceKey())||'{}')};}catch{this.dashboardCards={tables:true,notifications:true,activity:true};}}
  toggleDashboardCard(card:'tables'|'notifications'|'activity'){this.dashboardCards[card]=!this.dashboardCards[card];appPreferences.setItem(this.dashboardPreferenceKey(),JSON.stringify(this.dashboardCards));}
  loadDashboardActivity(){if(!this.canAccess('archive.logs')){this.dashboardActivity=[];this.dashboardActivityError='';return;}this.dashboardActivityLoading=true;this.dashboardActivityError='';this.api.audit(1,50).subscribe({next:result=>{this.dashboardActivity=result.items.slice(0,50);this.dashboardActivityLoading=false;},error:e=>{this.dashboardActivity=[];this.dashboardActivityLoading=false;this.dashboardActivityError=e?.error?.message||'Nie udało się pobrać aktywności. Sprawdź dostęp do dziennika i połączenie z API.';}});}
  get filteredPickerTables(){const q=this.tablePickerSearch.trim().toLocaleLowerCase('pl-PL');return q?this.tables.filter(table=>table.name.toLocaleLowerCase('pl-PL').includes(q)||table.description?.toLocaleLowerCase('pl-PL').includes(q)):this.tables;}
  private savedViewKey(tableId:string){return `zl-saved-views:${this.role}:${this.employeeId||this.identity}:${tableId}`;}
  loadSavedViews(tableId:string){try{this.savedViews=JSON.parse(appPreferences.getItem(this.savedViewKey(tableId))||'[]');}catch{this.savedViews=[];}}
  saveCurrentView(){if(!this.selected)return;const name=window.prompt('Nazwa zapisanego widoku:');if(!name?.trim())return;const view:SavedTableView={id:crypto.randomUUID(),name:name.trim().slice(0,80),search:this.search,sort:this.sort,descending:this.descending,filters:structuredClone(this.filters),filterLogic:this.filterLogic,visibleColumns:this.visibleColumnSelection? [...this.visibleColumnSelection]:this.visibleColumns.map(column=>column.name),showOnlyActive:this.showOnlyActive,pageSize:this.pageSize};this.savedViews=[...this.savedViews,view];this.selectedSavedViewId=view.id;appPreferences.setItem(this.savedViewKey(this.selected.id),JSON.stringify(this.savedViews));this.ok(`Zapisano widok „${view.name}”.`);}
  applySavedView(id:string){const view=this.savedViews.find(item=>item.id===id);if(!view)return;this.selectedSavedViewId=id;this.search=view.search;this.sort=view.sort;this.descending=view.descending;this.filters=structuredClone(view.filters);this.filterDrafts=structuredClone(view.filters);this.filterLogic=view.filterLogic;this.visibleColumnSelection=view.visibleColumns?[...view.visibleColumns]:null;this.showOnlyActive=view.showOnlyActive;this.pageSize=view.pageSize;this.page=1;this.loadRows();}
  deleteSavedView(id=this.selectedSavedViewId){if(!this.selected||!id)return;const view=this.savedViews.find(item=>item.id===id);if(!view||!confirm(`Usunąć zapisany widok „${view.name}”?`))return;this.savedViews=this.savedViews.filter(item=>item.id!==id);if(this.selectedSavedViewId===id)this.selectedSavedViewId='';appPreferences.setItem(this.savedViewKey(this.selected.id),JSON.stringify(this.savedViews));}
  openSavedViews(){if(!this.selected)return;this.modal='savedViews';}
  chooseSavedView(id:string){this.applySavedView(id);this.modal='';}
  get currentSavedViewName(){return this.savedViews.find(view=>view.id===this.selectedSavedViewId)?.name||'Bieżący układ';}
  openResourceList(row:Record<string,unknown>,columnName:string){const items=(Array.isArray(row['_lmResources'])?row['_lmResources']:[]) as ResourceListItem[];const direct=row[columnName];this.resourceListItems=[...(typeof direct==='string'&&direct.trim()?[{id:null,fileName:'Link z pola',resourceUrl:direct,length:0}]:[]),...items];this.modal='resources';}
  openResourceItem(item:ResourceListItem){if(item.resourceUrl){window.open(item.resourceUrl,'_blank','noopener,noreferrer');return;}if(item.id)this.previewRowAttachment({id:item.id,fileName:item.fileName,contentType:'application/octet-stream',length:item.length,createdAt:'',resourceUrl:null});}
  openNotificationTable(tableId:string,key:string|null){const table=this.tables.find(item=>item.id===tableId);if(!table)return;this.notificationRecordKey=key;this.showBrowse();this.selectTable(table,true);}
  showNotificationTableRows(){this.notificationRecordKey=null;this.page=1;this.loadRows();}
  showNotificationSettings(){this.workspaceMode='notification-settings';}
  showTableManagement(){this.workspaceMode='manage';this.manageSection='tables';}
  showArchiveManagement(){this.workspaceMode='manage';this.manageSection='archive';}
  showEmployees(section:'home'|'users'|'requests'|'archive'='home'){if(section==='archive'&&!this.moduleEnabled('archive'))return;this.employeeSection=section;this.workspaceMode='employees';if(section==='requests')this.requestSubsection='active';this.loadEmployees();}
  showAudit(){this.workspaceMode='audit';this.loadAudit();}
  showViewSettings(){this.workspaceMode='settings';this.viewSettingsTableId=this.selected?.id||this.tables[0]?.id||'';if(this.viewSettingsTableId)this.loadViewSettingsDraft(this.viewSettingsTableId);}
  showGeneralSettings(){this.settingsPanel='general';this.workspaceMode='general-settings';}
  settingsPanel:'general'|'retention'|'buffer'='general';
  showBufferConfiguration(){this.settingsPanel='buffer';this.workspaceMode='general-settings';}
  showRetentionSettings(){this.settingsPanel='retention';this.workspaceMode='general-settings';}
  showBufferSettings(){this.workspaceMode='buffer';}
  showBackupSettings(){this.workspaceMode='backups';}
  showBackupConfiguration(){this.workspaceMode='backup-settings';}
  showBackupRetention(){this.workspaceMode='backup-retention';}
  showAdminArchive(){this.workspaceMode='archive';}
  showArchiveHome(){this.workspaceMode='archive-home';}
  archivedTables:ArchivedTable[]=[];
  tableArchiveLoading=false;
  tableArchiveBusy=false;
  showTableArchive(){
    if(!this.isAdmin||!this.moduleEnabled('archive'))return;
    this.workspaceMode='table-archive';
    this.loadTables();
    this.loadArchivedTables();
  }

  private loadArchivedTables(){
    this.tableArchiveLoading=true;
    this.api.archivedTables().subscribe({
      next:tables=>{this.archivedTables=tables;this.tableArchiveLoading=false;},
      error:error=>{this.tableArchiveLoading=false;this.fail(error);}
    });
  }

  setTableArchived(table:ManagedTable|ArchivedTable, archive:boolean){
    if(this.tableArchiveBusy)return;
    if(archive&&this.archiveTableId===table.id&&this.archiveQueue.length){
      this.fail(new Error('Najpierw zatwierdź albo anuluj paczkę rekordów tej tabeli.'));
      return;
    }
    const prompt=archive
      ? `Przenieść tabelę „${table.name}” do archiwum? Zniknie z przeglądania i eksportu. Dane i uprawnienia zostaną zachowane.`
      : `Przywrócić tabelę „${table.name}” do pracy z dotychczasowymi uprawnieniami?`;
    if(!confirm(prompt))return;

    this.tableArchiveBusy=true;
    this.api.setTableArchived(table.id,archive).subscribe({
      next:()=>{
        this.tableArchiveBusy=false;
        if(archive&&this.selected?.id===table.id){this.selected=null;this.modal='';}
        this.loadTables();
        this.loadArchivedTables();
        this.ok(archive?'Przeniesiono tabelę do archiwum.':'Przywrócono tabelę do pracy.');
      },
      error:error=>{this.tableArchiveBusy=false;this.fail(error);}
    });
  }

  settingsCategory:'overview'|'general'|'data'|'workflow'|'backups'|'contact'|'workgroups'='overview';
  showSettingsHome(){this.settingsCategory='overview';this.workspaceMode='settings-home';this.refreshModuleSettings();}
  refreshModuleSettings(){
    this.api.supportStatus().subscribe({next:value=>{
      this.supportEnabled=value.enabled;
      this.passwordResetRequestsEnabled=value.passwordResetRequestsEnabled;
      this.employeeArchiveEnabled=value.employeeArchiveEnabled;
      this.hiddenModules=value.hiddenModules??[];
      this.tutorialModulesReady=true;
      this.ensureAvailableWorkspace();
      if(this.isAdmin)this.loadPasswordResetRequests();
    },error:()=>{}});
  }
  private ensureAvailableWorkspace(){
    if(this.moduleEnabled(this.moduleForWorkspace(this.workspaceMode))&&this.workspaceMode!=='unavailable')return;
    this.modal='';
    this.workspaceMode=this.availableWorkspace();
  }
  openModuleSettings(key:string){
    if(!this.isAdmin||!this.moduleEnabled(key))return;
    if(key==='notifications')this.showNotificationSettings();
    if(key==='buffer')this.showBufferConfiguration();
    if(key==='archive')this.showRetentionSettings();
  }
  openSettingsCategory(category:'general'|'data'|'workflow'|'backups'|'contact'|'workgroups'){this.settingsCategory=category;}
  loadViewSettingsDraft(id:string){this.viewSettingsTableId=id;const table=this.tables.find(item=>item.id===id);this.viewSettingsDraft={activeColumnName:null,activeOnlyByDefault:false,visibleColumns:table?.columns.map(column=>column.name)||[],historyRelations:[]};this.api.viewSettings(id).subscribe({next:settings=>{if(this.viewSettingsTableId!==id)return;this.viewSettingsDraft=structuredClone(settings);this.viewSettingsDirty=false;},error:e=>this.fail(e)});}
  changeViewSettingsTable(id:string){if(id===this.viewSettingsTableId)return;if(this.viewSettingsDirty&&!confirm('Masz niezapisane zmiany ustawień tej tabeli. Zmienić tabelę i odrzucić te zmiany?'))return;this.loadViewSettingsDraft(id);}
  get viewSettingsTable(){return this.tables.find(table=>table.id===this.viewSettingsTableId)||null;}
  tableName(tableId:string){return this.tables.find(table=>table.id===tableId)?.name||'wybranej tabeli';}
  saveViewSettings(){if(!this.viewSettingsTableId)return;this.api.saveViewSettings(this.viewSettingsTableId,this.viewSettingsDraft).subscribe({next:()=>{this.viewSettingsDirty=false;this.ok('Zapisano ustawienia widoku i powiązań historii.');if(this.selected?.id===this.viewSettingsTableId){this.viewSettings=this.viewSettingsDraft;this.showOnlyActive=this.viewSettingsDraft.activeOnlyByDefault;this.visibleColumnSelection=null;this.page=1;this.loadRows();}},error:e=>this.fail(e)});}
  toggleVisibleColumn(name:string){const visible=this.viewSettingsDraft.visibleColumns;this.viewSettingsDraft.visibleColumns=visible.includes(name)?visible.filter(item=>item!==name):[...visible,name];this.viewSettingsDirty=true;}
  showAllConfiguredColumns(){if(this.viewSettingsTable)this.viewSettingsDraft.visibleColumns=this.viewSettingsTable.columns.map(column=>column.name);this.viewSettingsDirty=true;}
  showAllBrowseColumns(){this.visibleColumnSelection=(this.selected?.columns||[]).filter(column=>this.viewSettings.visibleColumns.includes(column.name)).map(column=>column.name);this.savePersonalVisibleColumns();}
  // A user's saved selection takes precedence over the administrator's default;
  // table and column grants still constrain the choices returned by the API.
  private savePersonalVisibleColumns(){if(this.isAdmin||!this.selected||this.visibleColumnSelection===null)return;const tableId=this.selected.id;const names=this.visibleColumnSelection.filter(name=>this.selected?.columns.some(column=>column.name===name));this.personalColumnsPending={tableId,names};this.flushPersonalColumns();}
  private clearPersonalVisibleColumns(){if(this.isAdmin||!this.selected)return;this.personalColumnsPending={tableId:this.selected.id,names:null};this.flushPersonalColumns();}
  private flushPersonalColumns(){if(this.personalColumnsSaving||!this.personalColumnsPending)return;const pending=this.personalColumnsPending;this.personalColumnsPending=null;this.personalColumnsSaving=true;const request=pending.names===null?this.api.clearPersonalColumns(pending.tableId):this.api.savePersonalColumns(pending.tableId,pending.names);request.subscribe({next:()=>{this.personalColumnsSaving=false;this.flushPersonalColumns();},error:e=>{this.personalColumnsSaving=false;this.fail(e);this.flushPersonalColumns();}});}
  tableColumns(tableId:string){return this.tables.find(table=>table.id===tableId)?.columns||[];}
  addHistoryRelation(){const source=this.viewSettingsTable;if(!source)return;this.viewSettingsDraft.historyRelations.push({targetTableId:source.id,sourceColumnName:'',targetColumnName:'',label:'Powiązane rekordy',conditionColumnName:null,conditionOperator:'eq',conditionValue:''});this.historyPreview=null;this.viewSettingsDirty=true;}
  compatibleHistoryTargetColumns(relation:HistoryRelation){const source=this.viewSettingsTable?.columns.find(column=>column.name===relation.sourceColumnName);return this.tableColumns(relation.targetTableId).filter(column=>column.dataType===source?.dataType);}
  changeHistoryTarget(relation:HistoryRelation,targetId:string){relation.targetTableId=targetId;relation.targetColumnName=this.compatibleHistoryTargetColumns(relation)[0]?.name||'';this.viewSettingsDirty=true;this.historyPreview=null;}
  changeHistorySource(relation:HistoryRelation,sourceName:string){relation.sourceColumnName=sourceName;if(this.historyLookupMustBeFilled(relation)&&relation.conditionOperator==='isEmpty')this.changeHistoryConditionOperator(relation,'isNotEmpty');relation.targetColumnName=this.compatibleHistoryTargetColumns(relation)[0]?.name||'';this.viewSettingsDirty=true;this.historyPreview=null;}
  changeHistoryConditionColumn(relation:HistoryRelation,name:string){relation.conditionColumnName=name||null;relation.conditionOperator=this.historyLookupMustBeFilled(relation)?'isNotEmpty':'eq';relation.conditionValue=this.viewSettingsTable?.columns.find(column=>column.name===name)?.dataType==='BOOLEAN'?'true':'';relation.conditionSourceColumnName=null;this.viewSettingsDirty=true;this.historyPreview=null;}
  historyConditionIsBoolean(name:string|null|undefined){return this.viewSettingsTable?.columns.find(column=>column.name===name)?.dataType==='BOOLEAN';}
  historyConditionSources(relation:HistoryRelation){const target=this.viewSettingsTable?.columns.find(column=>column.name===relation.conditionColumnName);return (this.viewSettingsTable?.columns||[]).filter(column=>column.name!==target?.name&&column.dataType===target?.dataType);}
  setHistoryConditionSource(relation:HistoryRelation,name:string){relation.conditionSourceColumnName=name||null;this.viewSettingsDirty=true;}
  changeHistoryConditionMode(relation:HistoryRelation,mode:'value'|'field'){relation.conditionSourceColumnName=mode==='field'?this.historyConditionSources(relation)[0]?.name||null:null;if(mode==='value'&&!relation.conditionValue)relation.conditionValue=this.historyConditionIsBoolean(relation.conditionColumnName)?'true':'';this.viewSettingsDirty=true;}
  historyLookupMustBeFilled(relation: HistoryRelation) {
    return !!relation.conditionColumnName && relation.conditionColumnName === relation.sourceColumnName;
  }
  changeHistoryConditionOperator(relation: HistoryRelation, operator: string) {
    relation.conditionOperator = operator;
    if (operator === 'isEmpty' || operator === 'isNotEmpty') {
      relation.conditionSourceColumnName = null;
    }
    this.viewSettingsDirty = true;
    this.historyPreview = null;
  }
  historyConditionOperators=[{value:'eq',label:'równa się'},{value:'neq',label:'nie równa się'},{value:'isEmpty',label:'jest puste'},{value:'isNotEmpty',label:'nie jest puste'}];
  rowMeetsHistoryCondition(row:Record<string,unknown>,relation:HistoryRelation){if(!relation.conditionColumnName)return true;const value=row[relation.conditionColumnName];const expected=relation.conditionSourceColumnName?row[relation.conditionSourceColumnName]:relation.conditionValue;switch(relation.conditionOperator){case'isEmpty':return value===null||value===undefined||value==='';case'isNotEmpty':return value!==null&&value!==undefined&&value!=='';case'neq':return String(value??'').toLocaleLowerCase()!==String(expected??'').toLocaleLowerCase();default:return String(value??'').toLocaleLowerCase()===String(expected??'').toLocaleLowerCase();}}
  get historyActiveColumnName(){const configured=this.selected?.columns.find(column=>column.name===this.viewSettings.activeColumnName&&column.dataType==='BOOLEAN');return configured?.name||this.selected?.columns.find(column=>column.dataType==='BOOLEAN'&&['czy_aktualne','is_current','active','is_active','aktywne'].includes(column.name.toLocaleLowerCase()))?.name||null;}
  rowHistoryEnabled(row:Record<string,unknown>){const activeColumn=this.historyActiveColumnName;if(!activeColumn||row[activeColumn]!==true)return false;return this.viewSettings.historyRelations.some(relation => {
    const lookup = row[relation.sourceColumnName];
    return lookup !== null && lookup !== undefined && lookup !== '' && this.rowMeetsHistoryCondition(row, relation);
  });}
  previewHistoryRelation(index:number){
    const source=this.viewSettingsTable;const relation=this.viewSettingsDraft.historyRelations[index];
    if(!source||!relation)return;
    this.historyPreview={index,loading:true,message:'Szukam przykładowych, niepustych wartości…',matches:[]};
    this.api.rows(source.id,1,100,'','',false,[],'AND',true).subscribe({
      next:page=>{
        const values=[...new Set(page.items.filter(row=>this.rowMeetsHistoryCondition(row,relation))
          .map(row=>row[relation.sourceColumnName]).filter(value=>value!==null&&value!==undefined&&value!=='').map(value=>String(value)))].slice(0,5);
        if(!values.length){
          const reason=relation.conditionColumnName?'spełniających warunek i mających wartość w polu źródłowym':'z wartością w polu źródłowym';
          this.historyPreview={index,loading:false,message:`W pierwszych ${page.items.length} rekordach nie ma ${reason}. Puste wartości nie tworzą powiązań.`,matches:[]};return;
        }
        const key=source.columns.find(column=>column.isPrimaryKey);
        const requests=values.map(value=>{
          const filters:QueryFilter[]=[{column:relation.targetColumnName,operator:'eq',value}];
          if(relation.targetTableId===source.id&&key)filters.push({column:key.name,operator:'neq',value:String(page.items.find(row=>String(row[relation.sourceColumnName])===value)?.[key.name]??'')});
          return this.api.rows(relation.targetTableId,1,3,'','',false,filters,'AND',true).pipe(map(result=>({value,count:result.total})));
        });
        forkJoin(requests).subscribe({
          next:matches=>{const found=matches.filter(match=>match.count>0).length;this.historyPreview={index,loading:false,message:`Sprawdzono ${matches.length} różnych wartości. ${found} z nich ma dopasowanie w tabeli docelowej.`,matches};},
          error:error=>{this.historyPreview={index,loading:false,message:'Nie udało się sprawdzić dopasowań. Sprawdź wybrane pola i dostęp do tabeli.',matches:[]};this.fail(error);}
        });
      },
      error:error=>{this.historyPreview={index,loading:false,message:'Nie udało się pobrać przykładowych rekordów.',matches:[]};this.fail(error);}
    });
  }
  removeHistoryRelation(index:number){this.viewSettingsDraft.historyRelations.splice(index,1);this.historyPreview=null;this.viewSettingsDirty=true;}
  viewSettingsValid(){return this.viewSettingsDraft.historyRelations.every(relation=>{
    const hasCondition=!relation.conditionColumnName||(!!this.viewSettingsTable?.columns.some(column=>column.name===relation.conditionColumnName)&&['eq','neq','isEmpty','isNotEmpty'].includes(relation.conditionOperator||'')&&(!['eq','neq'].includes(relation.conditionOperator||'')||(relation.conditionSourceColumnName?this.historyConditionSources(relation).some(column=>column.name===relation.conditionSourceColumnName):!!relation.conditionValue)));
    return !!relation.sourceColumnName&&!!relation.targetColumnName&&this.compatibleHistoryTargetColumns(relation).some(column=>column.name===relation.targetColumnName)&&hasCondition;
  });}
  get visibleColumns(){const columns=this.selected?.columns||[];const names=this.visibleColumnSelection??this.viewSettings.visibleColumns;return columns.filter(column=>names.includes(column.name));}
  isColumnVisible(name:string){return this.visibleColumns.some(column=>column.name===name);}
  toggleBrowseColumn(name:string){const visible=this.visibleColumnSelection??[...this.viewSettings.visibleColumns];this.visibleColumnSelection=visible.includes(name)?visible.filter(item=>item!==name):[...visible,name];this.savePersonalVisibleColumns();}
  get historyEnabled(){return this.viewSettings.historyRelations.length>0&&!!this.keyColumn()&&!!this.historyActiveColumnName;}
  tableFullscreen = false;
  openTableFullscreen(dialog: HTMLDialogElement) {
    dialog.showModal();
    this.tableFullscreen = true;
    requestAnimationFrame(() => dialog.querySelector<HTMLElement>('[autofocus]')?.focus());
  }
  closeTableFullscreen(dialog: HTMLDialogElement) {
    dialog.close();
    this.tableFullscreen = false;
    requestAnimationFrame(() => document.getElementById('expand-table-button')?.focus());
  }
  cancelTableFullscreen(event: Event, dialog: HTMLDialogElement) {
    event.preventDefault();
    if (this.modal === 'archive') this.cancelArchiveOperation();
    else if (this.modal) this.modal = '';
    else this.closeTableFullscreen(dialog);
  }
  openRowHistory(row:Record<string,unknown>){if(!this.isAdmin&&!this.canAccess('records.history')){this.fail({error:{message:'Brak uprawnień do historii zmian tego rekordu.'}});return;}const key=this.keyColumn();if(!this.selected||!key)return;const sourceTable=this.selected;const recordKey=row[key.name];this.historyError='';this.dismissAlert();this.recordContextLoading=true;this.recordContextActivity=[];this.recordContextAttachments=[];this.api.rowHistory(sourceTable.id,recordKey).subscribe({next:result=>{this.historyResult=result;this.historySourceValues={...row};this.historySourceTableId=sourceTable.id;this.historyView='comparison';this.modal='history';this.api.recordActivity(sourceTable.id,recordKey).subscribe({next:context=>{this.recordContextActivity=context.events.map(event=>({id:event.id,actor:event.actor,employeeId:null,department:null,operation:event.operation,tableName:sourceTable.name,createdAt:event.createdAt,details:event.details}));this.recordContextAttachments=context.attachments;this.recordContextLoading=false;},error:()=>this.recordContextLoading=false});},error:e=>{this.recordContextLoading=false;this.historyError=this.requestMessage(e,'Nie udało się wczytać historii rekordu. Sprawdź uprawnienia oraz konfigurację powiązań historii i spróbuj ponownie.');}});}
  historyPaths(groups:HistoryGroupResult[]):HistoryPathItem[][]{const paths:HistoryPathItem[][]=[];const currentTable=this.tables.find(table=>table.id===this.historySourceTableId);const currentItem:HistoryItemResult={key:String(this.historyResult?.sourceKey||''),values:this.historySourceValues,children:[]};const visit=(items:HistoryItemResult[],tableId:string,tableName:string,path:HistoryPathItem[])=>{for(const item of items){const next=[...path,{item,tableId,tableName}];const children=item.children;if(children.length)for(const group of children)visit(group.items,group.tableId,group.tableName,next);else{const current={item:currentItem,tableId:this.historySourceTableId,tableName:currentTable?.name||this.historyResult?.sourceTable||''};paths.push([...next.reverse(),current]);}}};for(const group of groups)visit(group.items,group.tableId,group.tableName,[]);return paths;}
  historyTimeline(groups:HistoryGroupResult[]):HistoryTimelineEntry[]{const entries:HistoryTimelineEntry[]=[];const visit=(items:HistoryItemResult[],tableId:string,tableName:string,label:string,depth:number)=>{for(const item of items){entries.push({item,tableId,tableName,relationLabel:label,depth,index:entries.length+1});for(const child of item.children)visit(child.items,child.tableId,child.tableName,child.label,depth+1);}};for(const group of groups)visit(group.items,group.tableId,group.tableName,group.label,0);const chronological=(entry:HistoryTimelineEntry)=>{const columns=this.tableColumns(entry.tableId);const dateColumn=columns.find(column=>/^(data_?(dodania|utworzenia)|created_?at|date_?added)$/i.test(column.name));const value=dateColumn?entry.item.values[dateColumn.name]:null;const date=value?new Date(String(value)).getTime():NaN;if(Number.isFinite(date))return date;const key=Number(entry.item.key);return Number.isFinite(key)?key:entry.index;};return entries.sort((left,right)=>chronological(left)-chronological(right)).map((entry,index)=>({...entry,depth:0,index:index+1}));}
  historyComparisonColumns(path:HistoryPathItem[]){const columns:{tableId:string;name:string;label:string}[]=[];const seen=new Set<string>();for(const entry of path)for(const column of this.tableColumns(entry.tableId)){if(column.isPrimaryKey||column.isAutoIncrement)continue;const id=entry.tableId+'\u0000'+column.name;if(!seen.has(id)){seen.add(id);columns.push({tableId:entry.tableId,name:column.name,label:column.name});}}return columns;}
  historyChanged(path:HistoryPathItem[],index:number,column:{tableId:string;name:string}){if(index===0)return false;const current=path[index],previous=path[index-1];return current.tableId===column.tableId&&previous.tableId===column.tableId&&current.item.values[column.name]!==previous.item.values[column.name];}
  historyColumnType(tableId:string,name:string){return this.tableColumns(tableId).find(column=>column.name===name)?.dataType||'';}
  historyValue(value:unknown,type=''){return this.formatCellValue(value,type);}
  auditDateTime(value:string){const date=new Date(value);return Number.isNaN(date.getTime())?value:new Intl.DateTimeFormat('pl-PL',{timeZone:this.timezoneId,day:'2-digit',month:'2-digit',year:'numeric',hour:'2-digit',minute:'2-digit'}).format(date);}
  auditTime(value:string){const date=new Date(value);return Number.isNaN(date.getTime())?value:new Intl.DateTimeFormat('pl-PL',{timeZone:this.timezoneId,hour:'2-digit',minute:'2-digit'}).format(date);}
  formatTableCell(tableId:string,columnName:string,value:unknown){const type=this.tableColumns(tableId).find(column=>column.name===columnName)?.dataType||'';return this.formatCellValue(value,type);}
  formatCellValue(value:unknown,type=''){if(value===null||value===undefined||value==='')return '–';const bool=this.booleanValue(value,type);if(bool!==null)return this.booleanLabel(bool);const text=String(value);if(type==='TIME'||/^\d{2}:\d{2}(?::\d{2})?$/.test(text))return text.slice(0,8);if(type==='DATE'||/^\d{4}-\d\d-\d\d$/.test(text)){const match=/^(\d{4})-(\d{2})-(\d{2})/.exec(text);if(!match)return text;const date=new Date(Date.UTC(+match[1],+match[2]-1,+match[3],12));return new Intl.DateTimeFormat('pl-PL',{timeZone:'UTC',day:'2-digit',month:'2-digit',year:'numeric'}).format(date);}if(type==='TIMESTAMP'||/^\d{4}-\d\d-\d\dT/.test(text)){const date=new Date(text);return Number.isNaN(date.getTime())?text:new Intl.DateTimeFormat('pl-PL',{timeZone:this.timezoneId,day:'2-digit',month:'2-digit',year:'numeric',hour:'2-digit',minute:'2-digit'}).format(date);}return text;}
  openArchiveSummary(){const table=this.tables.find(candidate=>candidate.id===this.archiveTableId);if(table)this.selected=table;this.modal='archiveSummary';}
  editTableMetadata(table:ManagedTable){this.tableDraft={id:table.id,name:table.name,description:table.description||''};this.modal='tableEdit';}
  saveTableMetadata(){this.api.updateTable(this.tableDraft.id,this.tableDraft.name,this.tableDraft.description).subscribe({next:()=>{this.modal='';this.ok('Dane tabeli zostały zapisane.');this.loadTables();},error:e=>this.fail(e)});}
  deleteManagedTable(table:ManagedTable){this.setTableArchived(table,true);}
  get filteredManagedTables(){const query=this.tableManagementSearch.trim().toLocaleLowerCase();return this.tables.filter(table=>!query||`${table.name} ${table.description} ${table.columns.map(column=>column.name).join(' ')}`.toLocaleLowerCase().includes(query));}
  get archiveConfigTable(){return this.tables.find(table=>table.id===this.archiveConfigTableId)||null;}
  get filteredArchiveTables(){const query=this.archiveTableSearch.trim().toLocaleLowerCase();return this.tables.filter(table=>!query||`${table.name} ${table.description} ${table.columns.map(column=>column.name).join(' ')}`.toLocaleLowerCase().includes(query));}
  get archiveConfigColumns(){return (this.archiveConfigTable?.columns||[]).filter(column=>!column.isPrimaryKey&&!column.isAutoIncrement);}
  get editableArchiveColumns() {
    return (this.selected?.columns ?? []).filter(column => !column.isPrimaryKey && !column.isAutoIncrement &&
      this.archiveRulesInUse.some(rule => rule.columnName === column.name && rule.isEditable));
  }
  get editableNewArchiveColumns() { return (this.selected?.columns ?? []).filter(column => !column.isPrimaryKey && !column.isAutoIncrement && this.archiveRulesInUse.some(rule => rule.columnName === column.name && rule.isNewEditable)); }
  loadArchiveConfig(tableId: string) {
    if (this.archiveSaving || (this.archiveConfigDirty && tableId === this.archiveConfigTableId)) return;
    if (this.archiveConfigDirty && !confirm('Odrzucić niezapisane ustawienia tej tabeli?')) return;
    this.archiveConfigTableId = tableId;
    this.archiveConfigDirty = false;
    this.archiveConfigLoading = true;
    this.archiveLoadFailed = false;
    this.archiveSettings = [];
    this.api.archiveConfig(tableId).subscribe({
      next: settings => {
        if (this.archiveConfigTableId !== tableId) return;
        this.archiveSettings = settings;
        this.archiveConfigLoading = false;
      },
      error: error => {
        if (this.archiveConfigTableId !== tableId) return;
        this.archiveConfigLoading = false;
        this.archiveLoadFailed = true;
        this.fail(error);
      }
    });
  }
  archiveSetting(columnName:string){return this.archiveSettings.find(setting=>setting.columnName===columnName);}
  toggleArchiveField(columnName:string){const setting=this.archiveSetting(columnName);if(setting){setting.isEditable=!setting.isEditable;this.archiveConfigDirty=true;}}
  archiveSources(target:Column){return (this.archiveConfigTable?.columns||[]).filter(source=>compatibleSource(source,target)&&source.name!==target.name);}
  toggleArchiveAutomation(columnName:string){const setting=this.archiveSetting(columnName);const column=this.archiveConfigTable?.columns.find(item=>item.name===columnName);if(setting&&column){setting.isAutomated=!setting.isAutomated;setting.sourceColumnId=null;setting.defaultValue=column.dataType==='BOOLEAN'?false:null;this.archiveConfigDirty=true;}}
  setOldArchiveDefault(columnName:string,value:unknown){const setting=this.archiveSetting(columnName);if(setting){setting.defaultValue=value;setting.sourceColumnId=null;this.archiveConfigDirty=true;}}
  changeOldArchiveMode(columnName:string,mode:'set'|'copy'){const setting=this.archiveSetting(columnName);const column=this.archiveConfigTable?.columns.find(item=>item.name===columnName);if(!setting||!column)return;setting.isAutomated=true;setting.sourceColumnId=mode==='copy'?this.archiveSources(column)[0]?.id||null:null;setting.defaultValue=mode==='set'&&column.dataType==='BOOLEAN'?false:null;this.archiveConfigDirty=true;}
  setOldArchiveSource(columnName:string,sourceId:string){const setting=this.archiveSetting(columnName);if(setting){setting.sourceColumnId=sourceId;this.archiveConfigDirty=true;}}
  toggleNewArchiveAutomation(columnName:string){const setting=this.archiveSetting(columnName);const column=this.archiveConfigTable?.columns.find(item=>item.name===columnName);if(setting&&column){setting.newRecordAction=setting.newRecordAction?null:{mode:'set',sourceColumnId:null,value:column.dataType==='BOOLEAN'?true:null};this.archiveConfigDirty=true;}}
  changeNewArchiveMode(columnName:string,mode:'set'|'copy'){const setting=this.archiveSetting(columnName);const column=this.archiveConfigTable?.columns.find(item=>item.name===columnName);if(!setting||!column)return;setting.newRecordAction={mode,sourceColumnId:mode==='copy'?this.archiveSources(column)[0]?.id||null:null,value:mode==='set'&&column.dataType==='BOOLEAN'?true:null};this.archiveConfigDirty=true;}
  setNewArchiveSource(columnName:string,sourceId:string){const setting=this.archiveSetting(columnName);if(setting?.newRecordAction){setting.newRecordAction={...setting.newRecordAction,mode:'copy',sourceColumnId:sourceId,value:null};this.archiveConfigDirty=true;}}
  setNewArchiveDefault(column:Column,value:unknown){const setting=this.archiveSetting(column.name);if(setting?.newRecordAction){setting.newRecordAction={mode:'set',sourceColumnId:null,value};this.archiveConfigDirty=true;}}
  setOldArchiveCurrent(column:Column,enabled:boolean){this.setOldArchiveDefault(column.name,enabled?this.defaultToken(column.dataType):null);}
  setNewArchiveCurrent(column:Column,enabled:boolean){this.setNewArchiveDefault(column,enabled?this.defaultToken(column.dataType):null);}
  resolveArchiveDefaults(values:Record<string,unknown>){for(const column of this.selected?.columns||[])if(values[column.name]===this.defaultToken(column.dataType))values[column.name]=this.currentDateTimeValue(column.dataType);return values;}
  private refreshCreationDateOnArchivedCopy(values:Record<string,unknown>,rules:ArchiveFieldRule[]){const creationDateNames=new Set(['datadodania','datadodaniarekordu','datautworzenia','createdat','createdon','createddate','dateadded','addedat']);for(const column of this.selected?.columns||[]){if(!['DATE','TIME','TIMESTAMP'].includes(column.dataType))continue;const normalized=column.name.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLowerCase().replace(/[^a-z0-9]/g,'');if(!creationDateNames.has(normalized))continue;const action=rules.find(item=>item.columnName===column.name)?.newRecordAction;if(action?.mode==='set'&&action.value!==this.defaultToken(column.dataType))continue;values[column.name]=this.currentDateTimeValue(column.dataType);}return values;}
  archiveRuleSummary(columnName:string){const rule=this.archiveSetting(columnName);if(!rule)return 'bez automatycznej zmiany';const column=this.archiveConfigTable?.columns.find(item=>item.name===columnName);const old=rule.isAutomated?rule.sourceColumnId?`stary: kopia z ${this.archiveConfigTable?.columns.find(item=>item.id===rule.sourceColumnId)?.name||'pola'}`:`stary: ${this.archiveDefaultLabel(rule.defaultValue)}`:'';const next=rule.newRecordAction?rule.newRecordAction.mode==='copy'?`nowy: kopia z ${this.archiveConfigTable?.columns.find(item=>item.id===rule.newRecordAction?.sourceColumnId)?.name||'pola'}`:`nowy: ${this.archiveDefaultLabel(rule.newRecordAction.value)}`:'';return [column?this.typeLabel(column.dataType):'',old,next].filter(Boolean).join(' · ')||'bez automatycznej zmiany';}
  archiveConfigValid(){return this.archiveSettings.every(rule=>{const target=this.archiveConfigTable?.columns.find(column=>column.name===rule.columnName);if(!target)return false;if(rule.isAutomated){if(rule.sourceColumnId&&!this.archiveSources(target).some(source=>source.id===rule.sourceColumnId))return false;if(!rule.sourceColumnId&&rule.defaultValue==null&&!target.isNullable)return false;}const action=rule.newRecordAction;if(action?.mode==='copy'&&(!action.sourceColumnId||!this.archiveSources(target).some(source=>source.id===action.sourceColumnId)))return false;if(action?.mode==='set'&&action.value==null&&!target.isNullable)return false;return true;});}
  archiveInputType(type:string){if(type==='BOOLEAN')return 'boolean';if(type==='DATE')return 'date';if(type==='TIME')return 'time';if(type==='TIMESTAMP')return 'datetime-local';if(type==='RESOURCE')return 'url';if(['INTEGER','BIGINT','DECIMAL','NUMERIC','DOUBLE PRECISION'].includes(type))return 'number';return 'text';}
  saveArchiveConfig() {
    if (this.archiveSaving || !this.archiveConfigTableId || !this.archiveConfigDirty || !this.archiveConfigValid()) return;
    this.archiveSaving = true;
    this.api.saveArchiveConfig(this.archiveConfigTableId, this.archiveSettings).subscribe({
      next: () => {
        this.archiveSaving = false;
        this.archiveConfigDirty = false;
        this.ok('Zapisano konfigurację archiwizacji.');
      },
      error: error => { this.archiveSaving = false; this.fail(error); }
    });
  }
  archiveDefaultLabel(value:unknown){if(value===null||value===undefined)return 'Brak wartości';if(typeof value==='boolean')return value?'Tak':'Nie';if(value==='CURRENT_DATE')return 'Aktualna data';if(value==='CURRENT_TIME')return 'Aktualna godzina';if(value==='CURRENT_TIMESTAMP')return 'Aktualna data i godzina';return String(value);}
  get filteredEmployees(){
    const query=this.employeeSearch.trim().toLocaleLowerCase('pl');
    return this.employees.filter(employee=>!query
      ||[employee.firstName,employee.lastName,employee.login,employee.department,employee.position,employee.id,employee.description]
        .join(' ').toLocaleLowerCase('pl').includes(query));
  }

  get employeePageCount(){return Math.max(1,Math.ceil(this.filteredEmployees.length/this.employeePageSize));}
  get currentEmployeePage(){return Math.min(this.employeePage,this.employeePageCount);}
  get visibleEmployees(){
    const start=(this.currentEmployeePage-1)*this.employeePageSize;
    return this.filteredEmployees.slice(start,start+this.employeePageSize);
  }

  get editedEmployee(){return this.employees.find(employee=>employee.id===this.editingEmployeeId);}
  get filteredEmployeeTables(){
    const query=this.employeeTableSearch.trim().toLocaleLowerCase('pl');
    return this.tables.filter(table=>!query||[table.name,table.description].join(' ').toLocaleLowerCase('pl').includes(query));
  }

  trackEmployee(_index:number,employee:Employee){return employee.id;}
  auditFrom='';
  auditTo='';
  auditOperation='';
  auditTableFilter='';
  auditNewestFirst=true;
  auditLoading=false;
  auditLoadError='';
  auditOperations:string[]=[];
  private auditRequest=0;

  resetAuditFilters(){
    this.auditSearch=this.auditFrom=this.auditTo=this.auditOperation=this.auditTableFilter='';
    this.auditNewestFirst=true;
    this.loadAudit();
  }

  operationLabel(operation:string){return ({READ:'odczytał dane',SEARCH:'wyszukał dane',EXPORT:'wyeksportował dane',AUDIT_EXPORT:'wyeksportował dziennik do CSV',WORKGROUP_MEMBERS_EXPORT:'wyeksportował członków grupy',ROW_CREATE:'dodał rekord',ROW_UPDATE:'edytował rekord',ROW_DELETE:'usunął rekord',ROW_BUFFER_RESTORE:'przywrócił wpis z bufora',AUTH_LOGIN:'zalogował się',AUTH_PASSWORD_CHANGE:'zmienił hasło',AUTH_2FA_ENABLED:'włączył 2FA',AUTH_2FA_DISABLED:'wyłączył 2FA',REPORT_CREATED:'utworzył dokument',REPORT_DELETED:'usunął dokument',AUDIT_PDF_EXPORT:'wyeksportował dziennik do PDF',ROW_ARCHIVE_BATCH:'zarchiwizował rekordy',ARCHIVE_CONFIG_CHANGE:'zmienił reguły archiwizacji',TABLE_CREATE:'utworzył tabelę',TABLE_UPDATE:'zmienił tabelę',TABLE_ARCHIVE:'zarchiwizował tabelę',TABLE_RESTORE:'przywrócił tabelę',TABLE_DELETE:'usunął tabelę',SCHEMA_ADD_COLUMN:'dodał kolumnę',SCHEMA_DROP_COLUMN:'usunął kolumnę',SCHEMA_RENAME_COLUMN:'zmienił nazwę kolumny',SCHEMA_CHANGE_TYPE:'zmienił typ kolumny',SCHEMA_COLUMN_PROPERTIES:'zmienił właściwości kolumny',SCHEMA_REORDER_COLUMNS:'zmienił kolejność kolumn',EMPLOYEE_CREATE:'dodał użytkownika',EMPLOYEE_ACCESS_CHANGE:'zmienił dostęp użytkownika',EMPLOYEE_ARCHIVE:'przeniósł użytkownika do archiwum',EMPLOYEE_RESTORE:'przywrócił użytkownika z archiwum',EMPLOYEE_DELETE:'trwale usunął użytkownika',EMPLOYEE_CREDENTIAL_RESET:'zresetował dane logowania',EMPLOYEE_RECOVERY_RENEW:'wygenerował kody odzyskiwania',PASSWORD_RESET_REQUEST_CREATED:'wysłał prośbę o reset hasła',PASSWORD_RESET_REQUEST_HANDLED:'obsłużył prośbę o reset hasła',PASSWORD_RESET_REQUEST_REJECTED:'odrzucił prośbę o reset hasła',SUPPORT_MODULE_SETTING_CHANGE:'zmienił dostępność kontaktu z administratorem',SUPPORT_TICKET_CREATE:'utworzył zgłoszenie',SUPPORT_MESSAGE_REPLY:'wysłał odpowiedź w zgłoszeniu',SUPPORT_TICKET_STATE:'zmienił status lub flagę zgłoszenia'} as Record<string,string>)[operation]||operation;}
  auditSummary(event:AuditItem){const details=this.auditDetails(event);const prefix=this.operationLabel(event.operation);if(event.operation==='ROW_CREATE')return 'Dodano rekord';if(event.operation==='ROW_UPDATE')return 'Zmieniono rekord';if(event.operation==='ROW_DELETE')return 'Usunięto rekord';if(event.operation.startsWith('SCHEMA_')){const column=details&&typeof details==='object'?(details.column||details.oldName||details.name):null;return `${prefix}${column?` · kolumna: ${column}`:''}`;}if(event.operation==='TABLE_CREATE')return `Utworzono tabelę${event.tableName?` „${event.tableName}”`:''}`;if(event.operation==='TABLE_DELETE')return `Usunięto tabelę${event.tableName?` „${event.tableName}”`:''}`;if(event.operation==='TABLE_UPDATE')return `Zmieniono ustawienia tabeli${event.tableName?` „${event.tableName}”`:''}`;return `${prefix}${event.tableName?` · ${event.tableName}`:''}`;}
  auditFields(event:AuditItem):string[]{const details=this.auditDetails(event);return details&&typeof details==='object'&&Array.isArray(details.fields)?details.fields.map(String):[];}
  auditIcon(operation:string){if(operation.includes('DELETE')||operation==='TABLE_DELETE')return '−';if(operation.includes('CREATE'))return '+';if(operation==='SEARCH'||operation==='READ')return '⌕';if(operation==='EXPORT')return '⇩';if(operation.includes('UPDATE')||operation.includes('CHANGE'))return '✎';return '•';}
  openAuditEvent(event:AuditItem){this.selectedAuditEvent=event;this.modal='auditDetail';}
  auditDetails(event:AuditItem){try{return JSON.parse(event.details);}catch{return event.details;}}
  effectiveFilters(){return this.filters;}
  resetFiltersAndColumns(){this.search='';this.sort='';this.descending=false;this.filters=[];this.filterDrafts=[];this.filterLogic='AND';this.clearPersonalVisibleColumns();this.visibleColumnSelection=null;this.showOnlyActive=this.viewSettings.activeOnlyByDefault;this.page=1;this.loadRows();}
  // Notification deep links use the same table screen, but fetch a single row
  // by primary key so users can inspect a match without scanning the full table.
  loadRows(){
    const tableId=this.selected?.id;
    if(!tableId)return;
    const load=++this.tableRowsRequest;
    this.loading=true;
    const request=this.notificationRecordKey?this.api.record(tableId,this.notificationRecordKey):
      this.api.rows(tableId,this.page,this.pageSize,this.search,this.sort,this.descending,this.effectiveFilters(),this.filterLogic,this.viewSettings.activeOnlyByDefault&&!this.showOnlyActive);
    request.subscribe({
      next:rows=>{if(load===this.tableRowsRequest&&this.selected?.id===tableId){this.data=rows;this.loading=false;}},
      error:error=>{if(load===this.tableRowsRequest&&this.selected?.id===tableId){this.loading=false;this.fail(error);}}
    });
  }
  private scheduleAlertClose(){if(this.alertTimer)clearTimeout(this.alertTimer);this.alertTimer=setTimeout(()=>{this.notice='';this.error='';this.alertTimer=null;},3000);}
  dismissAlert(){this.notice='';this.error='';if(this.alertTimer)clearTimeout(this.alertTimer);this.alertTimer=null;}
  private requestMessage(error:unknown,fallback='Nie udało się wykonać operacji. Sprawdź dane i spróbuj ponownie.'){if(error instanceof HttpErrorResponse){const message=error.error?.message;const requestId=error.error?.requestId;const suffix=typeof requestId==='string'?` (ID zgłoszenia: ${requestId})`:'';if(typeof message==='string'&&message.trim())return `${message}${suffix}`;return error.status===0?'Nie udało się połączyć z serwerem. Sprawdź połączenie i spróbuj ponownie.':`Serwer odrzucił żądanie (${error.status})${suffix}.`;}return error instanceof Error&&error.message?error.message:fallback;}
  fail(error:unknown){this.error=this.requestMessage(error,'Nie udało się połączyć z API.');this.notice='';this.scheduleAlertClose();}
  ok(message:string){this.notice=message;this.error='';this.scheduleAlertClose();}
  addFilterCondition(){this.filterDrafts=[...this.filterDrafts,{column:this.selected?.columns[0]?.name||'',operator:'eq',value:''}];}
  removeFilterCondition(index:number){this.filterDrafts=this.filterDrafts.filter((_,i)=>i!==index);this.applyFilters();}
  changeFilterColumn(filter:QueryFilter){filter.operator='eq';filter.value='';}
  applyFilters(){this.filters=this.filterDrafts.filter(f=>f.column&&(f.operator==='isEmpty'||f.operator==='isNotEmpty'||f.value.trim()!=='')).map(f=>({...f}));this.page=1;this.loadRows();}
  operatorsFor(columnName:string){const column=this.selected?.columns.find(c=>c.name===columnName);if(!column)return [];const type=column.dataType;const text=['VARCHAR','TEXT','RESOURCE','CHOICE'].includes(type);const comparable=['INTEGER','BIGINT','DECIMAL','NUMERIC','DOUBLE PRECISION','DATE','TIME','TIMESTAMP'].includes(type);const options=[{value:'eq',label:'równa się'},{value:'neq',label:'nie równa się'}];if(text)options.push({value:'contains',label:'zawiera'},{value:'startsWith',label:'zaczyna się od'},{value:'endsWith',label:'kończy się na'});if(comparable)options.push({value:'gt',label:'większa niż'},{value:'gte',label:'większa lub równa'},{value:'lt',label:'mniejsza niż'},{value:'lte',label:'mniejsza lub równa'});options.push({value:'isEmpty',label:'jest pusta'},{value:'isNotEmpty',label:'nie jest pusta'});return options;}
  filterInputType(columnName:string){const type=this.selected?.columns.find(c=>c.name===columnName)?.dataType||'';if(type==='BOOLEAN'||type==='CHOICE')return 'select';if(type==='DATE')return 'date';if(type==='TIME')return 'time';if(type==='TIMESTAMP')return 'datetime-local';if(type==='RESOURCE')return 'url';if(['INTEGER','BIGINT','DECIMAL','NUMERIC','DOUBLE PRECISION'].includes(type))return 'number';return 'text';}
  columnFor(name:string){return this.selected?.columns.find(column=>column.name===name)||null;}
  filterOperators(columnName:string){const type=this.selected?.columns.find(c=>c.name===columnName)?.dataType||'';return type==='BOOLEAN'?[{value:'eq',label:'równa się'},{value:'neq',label:'nie równa się'},{value:'isEmpty',label:'jest pusta'},{value:'isNotEmpty',label:'nie jest pusta'}]:this.operatorsFor(columnName);}
  sortBy(name:string){if(this.sort===name)this.descending=!this.descending;else {this.sort=name;this.descending=false;}this.loadRows();}
  addColumnDraft(){this.newColumns.push(NEW_COLUMN());} removeColumnDraft(i:number){if(this.newColumns.length>1)this.newColumns.splice(i,1);}
  setDraftColumnType(column:Column,type:string){column.dataType=type;if(!['INTEGER','BIGINT'].includes(type))column.isAutoIncrement=false;if(column.defaultValue&&!this.defaultTokenMatches(column.defaultValue,type))column.defaultValue=null;}
  setChoiceOptions(column:Column,value:string){column.options=value.split(/\r?\n/).map(item=>item.trim()).filter(Boolean).slice(0,100);}
  defaultToken(type:string){return type==='DATE'?'CURRENT_DATE':type==='TIME'?'CURRENT_TIME':type==='TIMESTAMP'?'CURRENT_TIMESTAMP':'';}
  defaultTokenMatches(value:string,type:string){return value===this.defaultToken(type);}
  setCurrentDefault(column:Column,enabled:boolean){column.defaultValue=enabled?this.defaultToken(column.dataType):null;}
  currentDefaultLabel(type:string){return type==='DATE'?'Ustaw aktualną datę':type==='TIME'?'Ustaw aktualną godzinę':type==='TIMESTAMP'?'Ustaw aktualną datę i godzinę':'';}
  hasCurrentDefault(type:string){return !!this.defaultToken(type);}
  isCurrentDefault(column:Column){return !!column.defaultValue&&this.defaultTokenMatches(column.defaultValue,column.dataType);}
  manualDefaultValue(column:Column){return this.isCurrentDefault(column)?'':column.defaultValue||'';}
  setNewColumnType(type:string){this.setDraftColumnType(this.newColumnDraft,type);}
  setColumnDraftDefault(enabled:boolean){if(!this.editingColumn)return;this.columnDraft.defaultValue=enabled?this.defaultToken(this.editingColumn.dataType):'';}
  isColumnDraftCurrentDefault(){return !!this.editingColumn&&this.columnDraft.defaultValue===this.defaultToken(this.editingColumn.dataType)&&!!this.defaultToken(this.editingColumn.dataType);}
  typeOptionsFor(column:Column|null){return column?.isAutoIncrement?DATA_TYPES.filter(type=>['INTEGER','BIGINT'].includes(type.value)):DATA_TYPES;}
  changeTypeOptionsFor(column:Column|null){return this.typeOptionsFor(column).filter(type=>type.value!=='CHOICE');}
  columnIdentifier(value:string){return columnIdentifier(value);}
  typeLabel(type:string){return DATA_TYPES.find(t=>t.value===type)?.label||type;}
  get createValidation(){if(!/^[a-zA-Z][a-zA-Z0-9_]{0,62}$/.test(this.newTable.name)||this.newTable.name.startsWith('_lm_'))return 'Nazwa tabeli: zacznij od litery, użyj liter bez polskich znaków, cyfr lub podkreśleń (maks. 63 znaki).';if(!this.newColumns.length)return 'Dodaj co najmniej jedną kolumnę.';if(this.newColumns.some(c=>c.dataType==='CHOICE'&&!(c.options||[]).length))return 'Każda kolumna typu Lista rozwijana musi mieć co najmniej jedną opcję.';const names=this.newColumns.map(c=>this.columnIdentifier(c.name));if(names.some(n=>!n||n.length>63))return 'Każda kolumna musi mieć nazwę. Użyj krótkich nazw.';if(new Set(names).size!==names.length)return 'Po uproszczeniu nazwy kolumn muszą być unikalne.';if(this.newColumns.filter(c=>c.isPrimaryKey).length!==1)return 'Wybierz dokładnie jeden klucz główny. Jest potrzebny do edycji, usuwania i archiwizacji rekordów.';if(this.newColumns.some(c=>c.isAutoIncrement&&!['INTEGER','BIGINT'].includes(c.dataType)))return 'Automatyczny numer wymaga typu liczby całkowitej.';return '';}
  createTable(){if(this.createValidation)return;this.createError='';const columns=this.newColumns.map(c=>({...c,name:this.columnIdentifier(c.name),isNullable:c.isPrimaryKey?false:c.isNullable}));this.api.createTable({...this.newTable,columns}).subscribe({next:()=>{this.modal='';this.ok('Tabela została utworzona.');this.loadTables();},error:e=>{this.createError=e instanceof HttpErrorResponse?(e.error?.message||`Nie udało się utworzyć tabeli (${e.status}).`):'Nie udało się połączyć z API.';}});}
  removeTable(){if(this.selected)this.setTableArchived(this.selected,true);}
  addColumn(){this.newColumnDraft=NEW_COLUMN();this.modal='addColumn';}
  saveNewColumn(){if(!this.selected)return;const column={...this.newColumnDraft,name:columnIdentifier(this.newColumnDraft.name),isNullable:this.newColumnDraft.isPrimaryKey?false:this.newColumnDraft.isNullable};this.api.addColumn(this.selected.id,column).subscribe({next:()=>{this.modal='structure';this.ok('Kolumna została dodana.');this.loadTables();},error:e=>this.fail(e)});}
  renameColumn(c:Column){if(!this.selected)return;const value=prompt('Nowa nazwa kolumny',c.name);if(!value||value===c.name)return;this.api.renameColumn(this.selected.id,c.name,value).subscribe({next:()=>{this.ok('Kolumna została zmieniona.');this.loadTables();},error:e=>this.fail(e)});}
  changeType(c:Column){this.changingColumn=c;this.changeTypeDraft=c.dataType;this.modal='changeType';}
  saveColumnType(){if(!this.selected||!this.changingColumn||this.changeTypeDraft===this.changingColumn.dataType)return;const column=this.changingColumn;const type=this.changeTypeDraft;if(!confirm(`Zmienić typ kolumny ${column.name} na „${this.typeLabel(type)}”? Niepasujące lub powodujące duplikaty wartości zostaną wyczyszczone; jeśli kolumna była wymagana, dopuścimy puste wartości.`))return;this.api.changeType(this.selected.id,column.name,type).subscribe({next:result=>{this.modal='structure';const details=[result.clearedValues?`Wyczyszczono ${result.clearedValues} wartości, których nie dało się bezpiecznie przenieść.`:'Wszystkie wartości udało się przekonwertować.',result.nullabilityRelaxed?'Kolumna dopuszcza teraz puste wartości.':'',result.defaultRemoved?'Usunięto niepasującą wartość domyślną.':''].filter(Boolean).join(' ');this.ok(`Zmieniono rodzaj danych. ${details}`);this.loadTables();},error:e=>this.fail(e)});}
  removeColumn(c:Column){if(!this.selected||!confirm(`Usunąć kolumnę ${c.name} i wszystkie jej wartości?`))return;this.api.deleteColumn(this.selected.id,c.name).subscribe({next:()=>{this.ok('Kolumna została usunięta.');this.loadTables();},error:e=>this.fail(e)});}
  editColumnProperties(c:Column){this.editingColumn=c;this.columnDraft={isPrimaryKey:c.isPrimaryKey,isNullable:c.isNullable,isUnique:c.isUnique,defaultValue:c.defaultValue||''};this.modal='column';}
  startColumnDrag(index:number,event:DragEvent){if(!(event.target as HTMLElement).closest('.drag-handle')){event.preventDefault();return;}this.draggedColumnIndex=index;event.dataTransfer?.setData('text/plain',String(index));if(event.dataTransfer)event.dataTransfer.effectAllowed='move';}
  dropColumn(index:number,event:DragEvent){event.preventDefault();const from=this.draggedColumnIndex>=0?this.draggedColumnIndex:Number(event.dataTransfer?.getData('text/plain'));this.draggedColumnIndex=-1;if(!this.selected||!Number.isInteger(from)||from<0||from>=this.selected.columns.length||from===index)return;const previous=[...this.selected.columns];const columns=[...previous];const [moved]=columns.splice(from,1);columns.splice(index,0,moved);this.selected={...this.selected,columns};this.api.reorderColumns(this.selected.id,columns.map(c=>c.name)).subscribe({next:()=>this.ok('Zapisano kolejność kolumn.'),error:e=>{if(this.selected)this.selected={...this.selected,columns:previous};this.fail(e);}});}
  setBooleanValue(column:string,value:boolean|null){this.draft[column]=value;}
  booleanSelected(column:string,value:boolean|null){const current=this.draft[column];return value===null?(current===null||current===undefined):current===value;}
  setArchiveDraftBoolean(stage:'archived'|'new',column:string,value:boolean|null){(stage==='archived'?this.archiveDraft:this.archiveCurrentDraft)[column]=value;}
  archiveDraftBooleanSelected(stage:'archived'|'new',column:string,value:boolean|null){const actual=(stage==='archived'?this.archiveDraft:this.archiveCurrentDraft)[column];return value===null?(actual===null||actual===undefined):actual===value;}
  saveColumnProperties(){if(!this.selected||!this.editingColumn)return;const c=this.editingColumn;const constrained=this.columnDraft.isPrimaryKey!==c.isPrimaryKey||this.columnDraft.isUnique!==c.isUnique||this.columnDraft.isNullable!==c.isNullable;if(constrained&&!confirm('Zmiana klucza, unikalności lub NULL może nie powieść się, jeśli istniejące dane naruszają nowe ograniczenie. Kontynuować?'))return;const request=this.api.updateColumnProperties(this.selected.id,c.name,{...this.columnDraft,defaultValue:this.columnDraft.defaultValue||null});request.subscribe({next:()=>{this.modal='structure';this.ok('Właściwości kolumny zostały zapisane.');this.loadTables();},error:e=>this.fail(e)});}
  openNewRow(){this.editingKey=null;this.originalRecord=null;this.pendingRecordChanges=[];this.draft={};this.recordAttachments=[];this.pendingRecordFiles=[];this.pendingRecordLinks=[];this.pendingRecordKey=null;this.attachmentMessage='';this.showResourceLinkForm=false;this.resourceLinkName='';this.resourceLinkUrl='';for(const column of this.selected?.columns||[]){if(column.isAutoIncrement)continue;const token=column.defaultValue;if(token===this.defaultToken(column.dataType)&&token)this.draft[column.name]=this.currentDateTimeValue(column.dataType);}this.modal='row';}
  private currentDateTimeValue(type:string){const parts=new Intl.DateTimeFormat('en-CA',{timeZone:this.timezoneId,year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23'}).formatToParts(new Date());const part=(name:string)=>parts.find(value=>value.type===name)?.value||'00';const date=`${part('year')}-${part('month')}-${part('day')}`;const time=`${part('hour')}:${part('minute')}:${part('second')}`;return type==='DATE'?date:type==='TIME'?time:`${date}T${part('hour')}:${part('minute')}`;}
  private timestampWithConfiguredOffset(value:unknown){if(typeof value!=='string'||/[zZ]|[+-]\d\d:\d\d$/.test(value))return value;const match=/^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(?::(\d{2}))?$/.exec(value);if(!match)return value;const [,year,month,day,hour,minute,second='00']=match;const desired=Date.UTC(+year,+month-1,+day,+hour,+minute,+second);let instant=desired;const formatter=new Intl.DateTimeFormat('en-CA',{timeZone:this.timezoneId,year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23'});for(let iteration=0;iteration<2;iteration++){const parts=formatter.formatToParts(new Date(instant));const part=(name:string)=>parts.find(item=>item.type===name)?.value||'00';const represented=Date.UTC(+part('year'),+part('month')-1,+part('day'),+part('hour'),+part('minute'),+part('second'));instant+=desired-represented;}return new Date(instant).toISOString();}
  reviewRecord:Record<string,unknown>|null=null;
  openRecordReview(row:Record<string,unknown>){this.dismissAlert();this.historyError='';this.reviewRecord=row;this.modal='rowReview';}
  enterRecordEdit(){if(!this.reviewRecord)return;const row=this.reviewRecord;if(!confirm('Przejść do trybu edycji tego rekordu?')||!confirm('Potwierdź ponownie. Zmiany będą zapisywane po kliknięciu „Zapisz rekord”.'))return;this.openEdit(row,true);}
  openEdit(row:Record<string,unknown>,confirmed=false){const key=this.keyColumn();if(!key)return;if(!confirmed&&(!confirm('Przejść do trybu edycji tego rekordu?')||!confirm('Potwierdź ponownie. Przed zapisem pokażę podsumowanie zmian.')))return;this.editingKey=row[key.name];this.originalRecord={...row};this.pendingRecordChanges=[];this.draft={...row};this.modal='row';this.loadRecordAttachments();}
  keyColumn(){return this.selected?.columns.find(c=>c.isPrimaryKey)||null;}
  saveRow(){if(!this.selected)return;const values=Object.fromEntries(this.selected.columns.filter(column=>Object.hasOwn(this.draft,column.name)).map(column=>[column.name,this.draft[column.name]]));if(this.editingKey!==null&&!this.confirmingRecordChanges&&this.originalRecord){this.pendingRecordChanges=this.selected.columns.filter(column=>Object.hasOwn(values,column.name)&&JSON.stringify(values[column.name]??null)!==JSON.stringify(this.originalRecord?.[column.name]??null)).map(column=>({name:column.name,before:this.originalRecord?.[column.name],after:values[column.name],type:column.dataType}));if(this.pendingRecordChanges.length){this.modal='rowChangeReview';return;}this.modal='';this.ok('Nie wykryto zmian w rekordzie.');return;}this.confirmingRecordChanges=false;for(const column of this.selected.columns)if(column.dataType==='TIMESTAMP'&&values[column.name])values[column.name]=this.timestampWithConfiguredOffset(values[column.name]);if(this.editingKey===null)this.api.insert(this.selected.id,values).subscribe({next:result=>{if(result.key!==null){this.editingKey=result.key;this.pendingRecordKey=result.key;this.originalRecord={...values};this.draft={...values};if(this.pendingRecordFiles.length||this.pendingRecordLinks.length)this.continuePendingAttachments();else this.finishNewRecordSave();}else if(this.pendingRecordFiles.length||this.pendingRecordLinks.length){this.attachmentMessage='Rekord został zapisany, ale tabela nie zwróciła klucza głównego. Dodaj klucz w strukturze tabeli, aby móc przypisać pliki i linki.';}else{this.modal='';this.ok('Rekord został zapisany.');this.loadRows();}},error:e=>this.fail(e)});else this.api.update(this.selected.id,this.editingKey,values).subscribe({next:()=>{this.modal='';this.pendingRecordChanges=[];this.originalRecord=null;this.ok('Rekord został zapisany.');this.loadRows();},error:e=>this.fail(e)});}
  confirmRecordChanges(){if(!this.pendingRecordChanges.length)return;this.confirmingRecordChanges=true;this.modal='row';this.saveRow();}
  loadRecordAttachments(){if(!this.selected||this.editingKey===null)return;this.attachmentsLoading=true;this.attachmentMessage='';this.api.recordAttachments(this.selected.id,this.editingKey).subscribe({next:items=>{this.recordAttachments=items;this.attachmentsLoading=false;},error:()=>{this.recordAttachments=[];this.attachmentsLoading=false;this.attachmentMessage='Nie udało się wczytać załączników.';}});}
  uploadAttachment(event:Event){const input=event.target as HTMLInputElement;const file=input.files?.[0];if(!file||!this.selected)return;const extension=file.name.toLowerCase().split('.').pop()||'';if(!['pdf','jpg','jpeg','png'].includes(extension)||file.size>15*1024*1024){this.attachmentMessage='Wybierz plik PDF, JPG lub PNG o wielkości do 15 MB.';input.value='';return;}if(this.editingKey===null){this.pendingRecordFiles.push(file);this.attachmentMessage=`Plik „${file.name}” zostanie dołączony po zapisaniu rekordu.`;input.value='';return;}this.attachmentBusy=true;this.attachmentMessage='';this.api.uploadRecordAttachment(this.selected.id,this.editingKey,file).subscribe({next:()=>{this.attachmentBusy=false;input.value='';this.loadRecordAttachments();},error:e=>{this.attachmentBusy=false;this.attachmentMessage=e?.error?.message||'Nie udało się dodać pliku.';input.value='';}});}
  addResourceLink(){if(!this.selected)return;const name=this.resourceLinkName.trim(),url=this.resourceLinkUrl.trim();if(!name||!url){this.attachmentMessage='Podaj nazwę i link do zasobu.';return;}if(!/^https:\/\//i.test(url)){this.attachmentMessage='Link musi zaczynać się od https://';return;}if(this.editingKey===null){this.pendingRecordLinks.push({name,url});this.showResourceLinkForm=false;this.resourceLinkName='';this.resourceLinkUrl='';this.attachmentMessage='Link zostanie dołączony po zapisaniu rekordu.';return;}this.attachmentBusy=true;this.attachmentMessage='';this.api.addRecordResourceLink(this.selected.id,this.editingKey,name,url).subscribe({next:()=>{this.attachmentBusy=false;this.showResourceLinkForm=false;this.resourceLinkName='';this.resourceLinkUrl='';this.loadRecordAttachments();},error:e=>{this.attachmentBusy=false;this.attachmentMessage=e?.error?.message||'Nie udało się dodać linku.';}});}
  removePendingAttachment(kind:'file'|'link',index:number){if(kind==='file')this.pendingRecordFiles=this.pendingRecordFiles.filter((_,i)=>i!==index);else this.pendingRecordLinks=this.pendingRecordLinks.filter((_,i)=>i!==index);}
  private finishNewRecordSave(){this.modal='';this.pendingRecordKey=null;this.loadRows();this.ok('Rekord i powiązane zasoby zostały zapisane.');}
  private continuePendingAttachments(){if(!this.selected||this.pendingRecordKey===null)return;const tableId=this.selected.id,key=this.pendingRecordKey;this.attachmentBusy=true;this.attachmentMessage='Dołączanie plików i linków…';const nextFile=()=>{const file=this.pendingRecordFiles[0];if(!file){nextLink();return;}this.api.uploadRecordAttachment(tableId,key,file).subscribe({next:()=>{this.pendingRecordFiles=this.pendingRecordFiles.slice(1);nextFile();},error:e=>{this.attachmentBusy=false;this.attachmentMessage=e?.error?.message||`Nie udało się dołączyć „${file.name}”. Wybierz „Ponów dołączanie”.`;}});};const nextLink=()=>{const link=this.pendingRecordLinks[0];if(!link){this.attachmentBusy=false;this.finishNewRecordSave();return;}this.api.addRecordResourceLink(tableId,key,link.name,link.url).subscribe({next:()=>{this.pendingRecordLinks=this.pendingRecordLinks.slice(1);nextLink();},error:e=>{this.attachmentBusy=false;this.attachmentMessage=e?.error?.message||`Nie udało się dołączyć linku „${link.name}”. Wybierz „Ponów dołączanie”.`;}});};nextFile();}
  retryPendingAttachments(){if(this.pendingRecordKey!==null&&!this.attachmentBusy)this.continuePendingAttachments();}
  openAttachmentLink(item:RecordAttachment){if(item.resourceUrl)window.open(item.resourceUrl,'_blank','noopener,noreferrer');}
  previewRowAttachment(item:RecordAttachment){if(!this.selected)return;const tab=window.open('about:blank','_blank');if(!tab){this.fail({error:{message:'Przeglądarka zablokowała nową kartę. Zezwól na wyskakujące okna i spróbuj ponownie.'}});return;}tab.document.title=item.fileName;tab.document.body.innerHTML='<p style="font:16px system-ui;padding:24px">Otwieranie załącznika…</p>';this.api.previewRecordAttachment(this.selected.id,item.id).subscribe({next:blob=>{const url=URL.createObjectURL(blob);tab.location.replace(url);setTimeout(()=>URL.revokeObjectURL(url),300000);},error:e=>{tab.close();this.fail(e);}});}
  previewContextAttachment(item:{id:string;fileName:string;resourceUrl:string|null}){if(item.resourceUrl){window.open(item.resourceUrl,'_blank','noopener,noreferrer');return;}if(!this.selected)return;const tab=window.open('about:blank','_blank');if(!tab){this.fail({error:{message:'Przeglądarka zablokowała nową kartę. Zezwól na wyskakujące okna i spróbuj ponownie.'}});return;}tab.document.title=item.fileName;this.api.previewRecordAttachment(this.selected.id,item.id).subscribe({next:blob=>{const url=URL.createObjectURL(blob);tab.location.replace(url);setTimeout(()=>URL.revokeObjectURL(url),300000);},error:e=>{tab.close();this.fail(e);}});}
  previewAttachment(item:RecordAttachment){if(!this.selected||this.editingKey===null)return;const tab=window.open('about:blank','_blank');if(!tab){this.attachmentMessage='Przeglądarka zablokowała nową kartę. Zezwól na wyskakujące okna i spróbuj ponownie.';return;}tab.document.title=item.fileName;tab.document.body.innerHTML='<p style="font:16px system-ui;padding:24px">Otwieranie podglądu…</p>';this.api.downloadRecordAttachment(this.selected.id,this.editingKey,item.id).subscribe({next:blob=>{const url=URL.createObjectURL(blob);tab.location.replace(url);setTimeout(()=>URL.revokeObjectURL(url),60000);},error:()=>{tab.close();this.attachmentMessage='Nie udało się otworzyć podglądu załącznika.';}});}
  closeAttachmentPreview(){if(this.attachmentPreviewUrl)URL.revokeObjectURL(this.attachmentPreviewUrl);this.attachmentPreviewUrl='';this.attachmentPreviewName='';}
  downloadAttachment(item:RecordAttachment){if(!this.selected||this.editingKey===null)return;this.api.downloadRecordAttachment(this.selected.id,this.editingKey,item.id).subscribe({next:blob=>{const url=URL.createObjectURL(blob);const anchor=document.createElement('a');anchor.href=url;anchor.download=item.fileName;anchor.click();setTimeout(()=>URL.revokeObjectURL(url),10000);},error:()=>this.attachmentMessage='Nie udało się pobrać załącznika.'});}
  removeAttachment(item:RecordAttachment){if(!this.selected||this.editingKey===null||!confirm(`Usunąć załącznik „${item.fileName}”?`))return;this.api.deleteRecordAttachment(this.selected.id,this.editingKey,item.id).subscribe({next:()=>this.loadRecordAttachments(),error:e=>this.attachmentMessage=e?.error?.message||'Nie udało się usunąć załącznika.'});}
  attachmentSize(bytes:number){return bytes<1024*1024?`${Math.max(1,Math.round(bytes/1024))} KB`:`${(bytes/1024/1024).toFixed(1)} MB`;}
  beginArchive(row: Record<string, unknown>) {
    const table = this.selected;
    const key = this.keyColumn();
    if (!table || !key?.isAutoIncrement || this.archiveLoadingRow) return;
    const sourceKey = String(row[key.name]);
    if (this.archiveQueue.length >= 100) return this.fail(new Error('Paczka zawiera już 100 par.'));
    if (this.archiveTableId && this.archiveTableId !== table.id)
      return this.fail(new Error('Zatwierdź albo anuluj paczkę z innej tabeli.'));
    if (this.archiveQueue.some(item => item.key === sourceKey)) return this.fail(new Error('Ten rekord jest już w paczce.'));
    this.archiveLoadingRow = true;
    this.api.archiveConfig(table.id).subscribe({
      next: rules => {
        this.archiveLoadingRow = false;
        if (this.selected?.id !== table.id || this.workspaceMode !== 'browse') return;
        try { this.archiveDraft = this.resolveArchiveDefaults(archiveDraftFor('archived', table.columns, rules, row)); }
        catch (error) { this.fail(error); return; }
        this.archiveRulesInUse = rules;
        this.archiveOriginalDraft = {...row};
        this.archiveSourceKey = sourceKey;
        this.archiveEditIndex = null;
        this.archiveCurrentDraft = {};
        this.archiveNewBaseline = null;
        this.archiveStep = 'copy';
        this.modal = 'archive';
      },
      error: error => { this.archiveLoadingRow = false; this.fail(error); }
    });
  }

  continueArchive() {
    if (!this.selected) return;
    try {
      const next = this.refreshCreationDateOnArchivedCopy(this.resolveArchiveDefaults(archiveDraftFor('new', this.selected.columns, this.archiveRulesInUse,
        this.archiveOriginalDraft, this.archiveDraft)), this.archiveRulesInUse);
      const draft = {...next};
      // Preserve manual corrections after Wstecz, while still propagating other changes to the old draft.
      if (this.archiveNewBaseline) {
        for (const field of Object.keys(next)) {
          if (this.archiveCurrentDraft[field] !== this.archiveNewBaseline[field]) draft[field] = this.archiveCurrentDraft[field];
        }
      }
      this.archiveNewBaseline = next;
      this.archiveCurrentDraft = draft;
    } catch (error) { this.fail(error); return; }
    this.archiveStep = 'current';
  }
  editQueuedArchive(index:number,stage:'copy'|'current'){const item=this.archiveQueue[index];const table=this.tables.find(candidate=>candidate.id===this.archiveTableId);if(table)this.selected=table;this.archiveRulesInUse=item.rules;this.archiveNewBaseline=item.newBaseline;this.archiveEditIndex=index;this.archiveSourceKey=item.key;this.archiveOriginalDraft={...item.originalValues};this.archiveDraft={...item.archivedValues};this.archiveCurrentDraft={...item.newValues};this.archiveStep=stage;this.modal='archive';}
  addArchiveToQueue(){const item={newBaseline:this.archiveNewBaseline ?? {},rules:this.archiveRulesInUse,key:this.archiveSourceKey,archivedValues:{...this.archiveDraft},newValues:{...this.archiveCurrentDraft},originalValues:{...this.archiveOriginalDraft}};if(this.archiveEditIndex===null){if(this.selected)this.archiveTableId=this.selected.id;this.archiveQueue=[...this.archiveQueue,item];}else this.archiveQueue=this.archiveQueue.map((queued,index)=>index===this.archiveEditIndex?item:queued);this.archiveEditIndex=null;this.archiveStep='copy';this.modal='archiveSummary';}
  archiveFieldRows(item:{archivedValues:Record<string,unknown>;newValues:Record<string,unknown>;originalValues:Record<string,unknown>},stage:'archived'|'new'){const baseline=stage==='archived'?item.originalValues:item.archivedValues;const values=stage==='archived'?item.archivedValues:item.newValues;return (this.selected?.columns||[]).filter(column=>!column.isPrimaryKey&&!column.isAutoIncrement).map(column=>({name:column.name,value:values[column.name],changed:values[column.name]!==baseline[column.name]}));}
  private timestampArchiveValues(table:ManagedTable|undefined,values:Record<string,unknown>){const result={...values};for(const column of table?.columns||[])if(column.dataType==='TIMESTAMP'&&result[column.name])result[column.name]=this.timestampWithConfiguredOffset(result[column.name]);return result;}
  // The API commits prepared pairs atomically. Convert browser-entered wall times
  // to UTC instants at the boundary, using the currently configured office zone.
  finishArchiveBatch(){if(!this.archiveTableId||!this.archiveQueue.length)return;if(!confirm(`Zarchiwizować ${this.archiveQueue.length} par(y) rekordów?` )||!confirm('Potwierdź ponownie. Operacja zapisze archiwalne i nowe rekordy.'))return;const tableId=this.archiveTableId;const table=this.tables.find(candidate=>candidate.id===this.archiveTableId);const items=this.archiveQueue.map(({key,archivedValues,newValues})=>({key,archivedValues:this.timestampArchiveValues(table,archivedValues),newValues:this.timestampArchiveValues(table,newValues)}));this.api.archiveBatch(tableId,items).subscribe({next:result=>{const count=this.archiveQueue.length;const ids=result.createdIds.join(', ');this.archiveQueue=[];this.archiveTableId=null;this.modal='';this.ok(`Zapisano paczkę: ${count} par. Utworzone ID nowych rekordów: ${ids}.`);if(this.selected?.id===tableId)this.loadRows();else this.loadTables();},error:e=>this.fail(e)});}
  removeArchiveFromQueue(index:number){this.archiveQueue=this.archiveQueue.filter((_,i)=>i!==index);if(!this.archiveQueue.length)this.archiveTableId=null;}
  cancelArchiveOperation(){this.modal='';this.archiveEditIndex=null;this.archiveDraft={};this.archiveCurrentDraft={};}
  cancelArchiveBatch(){this.archiveQueue=[];this.archiveTableId=null;this.modal='';this.ok('Niezapisana paczka została anulowana. Żadne dane nie zostały zmienione.');}
  removeRow(row:Record<string,unknown>){const key=this.keyColumn();if(!this.selected||!key||!confirm('Przenieść rekord do bufora odzyskiwania? Administrator może go przywrócić przez okres ustawiony w Ustawieniach → Bufor danych.'))return;if(!confirm('Potwierdź usunięcie. Po upływie okresu buforowania kopia zostanie automatycznie usunięta.'))return;this.api.deleteRow(this.selected.id,row[key.name]).subscribe({next:()=>{this.modal='';this.reviewRecord=null;this.ok('Rekord przeniesiono do bufora odzyskiwania.');this.loadRows();},error:e=>this.fail(e)});}
  openResourceValue(value:unknown){if(typeof value==='string'&&/^https:\/\//i.test(value))window.open(value,'_blank','noopener,noreferrer');}
  exportCsv(){if(!this.selected)return;this.api.export(this.selected.id,this.search,this.sort,this.descending,this.effectiveFilters(),this.filterLogic,this.viewSettings.activeOnlyByDefault&&!this.showOnlyActive).subscribe({next:blob=>{const url=URL.createObjectURL(blob);const anchor=document.createElement('a');anchor.href=url;anchor.download=this.selected!.name+'.csv';anchor.click();URL.revokeObjectURL(url);this.ok('Eksport CSV został pobrany.');},error:e=>this.fail(e)});}
  employeeWorkgroups:Workgroup[]=[];
  private employeePermissionSeed:readonly string[]=DEFAULT_EMPLOYEE_PERMISSIONS;
  private readonly employeeTableOverrides=new Map<string,boolean>();

  get employeeSelectedGroup(){
    return this.employeeWorkgroups.find(group=>group.id===this.employeeDraft.workgroupId);
  }

  get employeeGroupTemplate(){
    return this.employeeSelectedGroup?.accessTemplate ?? null;
  }

  get employeeMissingGroupTables(){
    const selected=this.employeeDraft.tableIds??[];
    return (this.employeeGroupTemplate?.tableIds??[])
      .filter(id=>!selected.includes(id)&&this.employeeTableOverrides.get(id)!==false);
  }

  get employeeMissingGroupTableNames(){
    return this.employeeMissingGroupTables.map(id=>this.tables.find(table=>table.id===id)?.name??id).join(', ');
  }

  selectEmployeeWorkgroup(id:string|null){
    this.employeeDraft.workgroupId=id;
    if(this.editingEmployeeId)return;

    // Szablon jest punktem wyjścia. Ostatnie jawne zaznaczenie lub odznaczenie ma pierwszeństwo.
    const template=this.employeeGroupTemplate;
    const next=new Set(template?.tableIds??[]);
    for(const [tableId,allowed] of this.employeeTableOverrides){
      if(allowed)next.add(tableId);
      else next.delete(tableId);
    }
    this.employeeDraft.tableIds=[...next];
    this.employeeColumnDraft=Object.fromEntries(Object.entries(this.employeeColumnDraft).filter(([id])=>next.has(id)));

    const permissions=this.employeePermissionIds;
    if(permissions.length===this.employeePermissionSeed.length&&this.employeePermissionSeed.every(key=>permissions.includes(key))){
      this.employeePermissionSeed=template?.permissions??DEFAULT_EMPLOYEE_PERMISSIONS;
      this.employeeDraft.permissionsJson=JSON.stringify(this.employeePermissionSeed);
    }
  }

  addEmployeeGroupTables(){
    this.employeeDraft.tableIds=[...(this.employeeDraft.tableIds??[]),...this.employeeMissingGroupTables];
  }

  reviewMissingGroupTables(){
    if(!this.editingEmployeeId||this.employeeAccountBusy||!this.validateEmployeeProfile())return;
    this.addEmployeeGroupTables();
    this.openEmployeeStep(this.employeeSteps.length-1);
  }

  loadEmployeeGroupTemplate(){
    const template=this.employeeGroupTemplate;
    if(!template)return;
    this.employeeTableOverrides.clear();
    this.employeeDraft.tableIds=[...template.tableIds];
    this.employeeDraft.permissionsJson=JSON.stringify(template.permissions);
    this.employeeColumnDraft={};
  }

  employeeGrantedTableNames(employee:Employee){
    const granted=new Set(employee.grants?.map(grant=>grant.managedTableId));
    return this.tables.filter(table=>granted.has(table.id)).map(table=>table.name);
  }

  reviewNewEmployee(){
    if(this.editingEmployeeId||this.employeeAccountBusy||!this.validateEmployeeProfile())return;
    this.openEmployeeStep(this.employeeSteps.length-1);
  }

  employeeWorkgroupName(id?:string|null){
    if(!id)return 'Bez grupy';
    return this.employeeWorkgroups.find(group=>group.id===id)?.name
      ||this.employees.find(employee=>employee.workgroupId===id)?.workgroupName||'Nieznana grupa';
  }

  loadEmployees(){this.api.workgroups().subscribe({next:groups=>this.employeeWorkgroups=groups,error:error=>this.fail(error)});this.api.employees().subscribe({next:v=>this.employees=v,error:e=>this.fail(e)});this.api.archivedEmployees().subscribe({next:v=>this.archivedEmployees=v,error:e=>this.fail(e)});this.loadPasswordResetRequests();this.api.passwordResetRequestHistory().subscribe({next:v=>this.passwordResetRequestHistory=v,error:e=>this.fail(e)});}
  private loadPasswordResetRequests(){this.api.passwordResetRequests().subscribe({next:v=>this.passwordResetRequests=v,error:e=>this.fail(e)});}
  get employeePanel(){return this.employeeSteps[this.employeeStepIndex].id;}
  get employeeStepLabel(){return this.employeeSteps[this.employeeStepIndex].label;}
  get employeeDialogBusy(){return this.employeeAccountBusy&&(this.modal==='employee'||this.modal==='employeeCredentials');}
  get isFlowDialog(){return FLOW_DIALOGS.has(this.modal);}

  get employeeReviewTables(){
    return (this.employeeDraft.tableIds??[]).map(id=>({
      id,
      name:this.tables.find(table=>table.id===id)?.name??id,
      columns:this.employeeColumnDraft[id] as string[]|undefined
    }));
  }

  get employeeReviewPermissions(){
    const granted=new Set(this.employeePermissionIds);
    const groups=this.permissionGroups
      .map(group=>({label:group.label,keys:group.keys.filter(([key])=>granted.has(key))}))
      .filter(group=>group.keys.length>0);
    const keys=LEGACY_EMPLOYEE_PERMISSIONS.filter(([key])=>granted.has(key));
    if(keys.length)groups.push({label:'Dostępy z wcześniejszej konfiguracji',keys});
    return groups;
  }

  private openEmployeeEditor(){
    this.employeeStepIndex=0;
    this.employeeChanges=[];
    this.employeeConfirmationCode=this.employeeConfirmationInput='';
    this.employeeProfileValidationVisible=false;
    this.employeeTableSearch='';
    this.dismissAlert();
    this.modal='employee';
  }

  employeeProfileFieldError(key:EmployeeProfileField){
    const value=this.employeeDraft[key]?.trim()||'';
    if(!value)return 'Uzupełnij to pole.';
    return key!=='description'&&value.length>100?'Wpisz maksymalnie 100 znaków.':'';
  }

  private validateEmployeeProfile(){
    const missing=this.employeeProfileFields.find(field=>this.employeeProfileFieldError(field.key));
    if(!missing)return true;
    this.employeeStepIndex=0;
    this.employeeProfileValidationVisible=true;
    requestAnimationFrame(()=>document.getElementById(`employee-profile-${missing.key}`)?.focus());
    return false;
  }

  moveEmployeeStep(direction:-1|1){
    if(this.employeeAccountBusy)return;
    const index=this.employeeStepIndex+direction;
    if(index<0||index>=this.employeeSteps.length)return;
    if(direction===1&&this.employeePanel==='profile'&&!this.validateEmployeeProfile())return;
    this.openEmployeeStep(index);
  }

  private openEmployeeStep(index:number){
    this.employeeStepIndex=index;
    this.employeeConfirmationInput='';
    this.employeeChanges=this.employeePanel==='review'?this.collectEmployeeChanges():[];
    this.employeeConfirmationCode=this.employeeChanges.length?makeConfirmationCode():'';
    this.dismissAlert();
    requestAnimationFrame(()=>document.getElementById('employee-current-step')?.focus());
  }

  newEmployee(){
    this.closeAttachmentPreview();
    this.editingEmployeeId=null;
    this.employeeEditBaseline=null;
    this.employeeTableOverrides.clear();
    this.employeePermissionSeed=DEFAULT_EMPLOYEE_PERMISSIONS;
    this.employeeColumnDraft={};
    this.employeeDraft={firstName:'',lastName:'',department:'',position:'',description:'',extraFields:'{}',
      workgroupId:null,tableIds:[],permissionsJson:JSON.stringify(this.employeePermissionSeed)};
    this.openEmployeeEditor();
  }

  editEmployee(employee:Employee){
    this.editingEmployeeId=employee.id;
    this.employeeTableOverrides.clear();
    this.employeeColumnDraft={};
    for(const grant of employee.grants||[]){
      if(!grant.columnsJson)continue;
      try{this.employeeColumnDraft[grant.managedTableId]=JSON.parse(grant.columnsJson);}
      catch{this.employeeColumnDraft[grant.managedTableId]=[];}
    }
    const tableIds=employee.grants?.map(grant=>grant.managedTableId)||[];
    this.employeeDraft={...employee,tableIds};
    this.employeeEditBaseline={
      profile:{...employee},
      tableIds:[...tableIds],
      columns:{...this.employeeColumnDraft},
      permissions:this.employeePermissionIds
    };
    this.openEmployeeEditor();
  }

  private collectEmployeeChanges():EmployeeChange[]{
    const baseline=this.employeeEditBaseline;
    if(!baseline)return [];
    const changes:EmployeeChange[]=[];
    const describe=(id:string,label:string,before:string,after:string)=>{
      if(before!==after)changes.push({id,label,before,after});
    };

    for(const {key,label} of this.employeeProfileFields){
      describe(key,label,baseline.profile[key],this.employeeDraft[key]?.trim()||'');
    }

    describe('workgroup','Grupa pracownicza',this.employeeWorkgroupName(baseline.profile.workgroupId),
      this.employeeWorkgroupName(this.employeeDraft.workgroupId));

    const previousTables=new Set(baseline.tableIds);
    const nextTables=new Set(this.employeeDraft.tableIds);
    const describeAccess=(granted:boolean,columns:string[]|undefined)=>{
      if(!granted)return 'Brak dostępu';
      if(!columns)return 'Wszystkie kolumny';
      return columns.length?[...new Set(columns)].sort().join(', '):'Brak widocznych kolumn';
    };
    for(const id of new Set([...previousTables,...nextTables])){
      const name=this.tables.find(table=>table.id===id)?.name||id;
      describe(`table:${id}`,`Tabela · ${name}`,
        describeAccess(previousTables.has(id),baseline.columns[id]),
        describeAccess(nextTables.has(id),this.employeeColumnDraft[id]));
    }

    const previousPermissions=new Set(baseline.permissions);
    const nextPermissions=new Set(this.employeePermissionIds);
    const permissionEntries=[...this.permissionGroups.flatMap(group=>group.keys),...LEGACY_EMPLOYEE_PERMISSIONS];
    for(const [key,label] of permissionEntries){
      describe(`permission:${key}`,label,
        previousPermissions.has(key)?'Przyznane':'Brak',
        nextPermissions.has(key)?'Przyznane':'Brak');
    }
    return changes;
  }

  get employeeEditConfirmed(){
    return !!this.employeeConfirmationCode&&this.employeeConfirmationInput.toUpperCase()===this.employeeConfirmationCode;
  }

  openEmployeeCredentials(employee:Employee){
    this.editingEmployeeId=employee.id;
    this.dismissAlert();
    this.modal='employeeCredentials';
  }

  managePasswordResetRequest(request:PasswordResetRequest){
    const employee=this.employees.find(item=>item.id===request.employeeId);
    if(employee){this.cancelPasswordResetDecision();this.editEmployee(employee);}
  }

  beginPasswordResetDecision(request:PasswordResetRequest,outcome:'handled'|'rejected'){this.requestDecision={request,outcome};this.requestDecisionReason='';}
  cancelPasswordResetDecision(){this.requestDecision=null;this.requestDecisionReason='';}
  submitPasswordResetDecision(){const decision=this.requestDecision;const reason=this.requestDecisionReason.trim();if(!decision||!reason||reason.length>1000)return;this.api.resolvePasswordResetRequest(decision.request.id,decision.outcome,reason).subscribe({next:()=>{this.passwordResetRequests=this.passwordResetRequests.filter(item=>item.id!==decision.request.id);this.api.passwordResetRequestHistory().subscribe({next:value=>this.passwordResetRequestHistory=value,error:error=>this.fail(error)});this.cancelPasswordResetDecision();this.ok(decision.outcome==='handled'?'Oznaczono prośbę jako obsłużoną.':'Odrzucono prośbę.');},error:error=>this.fail(error)});}
  archiveEmployee(employee:Employee){if(this.employeeAccountBusy||!confirm(`Przenieść konto ${employee.firstName} ${employee.lastName} do archiwum? Użytkownik utraci dostęp, a jego uprawnienia zostaną zachowane.`))return;this.employeeAccountBusy=true;this.api.archiveEmployee(employee.id).subscribe({next:()=>{this.employeeAccountBusy=false;this.loadEmployees();this.ok('Przeniesiono użytkownika do archiwum.');},error:error=>this.failEmployeeAction(error)});}
  deleteEmployee(employee:Employee){
    if(this.employeeAccountBusy||!confirm(`Usunąć na stałe konto ${employee.firstName} ${employee.lastName}? Spowoduje to usunięcie jego dostępów i powiązanych rozmów. Tej operacji nie można cofnąć.`))return;
    this.employeeAccountBusy=true;
    this.api.deleteEmployeePermanently(employee.id).subscribe({
      next:()=>{this.employeeAccountBusy=false;this.loadEmployees();this.ok('Usunięto użytkownika.');},
      error:error=>this.failEmployeeAction(error)
    });
  }
  restoreEmployee(employee:Employee){if(this.employeeAccountBusy)return;this.employeeAccountBusy=true;this.api.restoreEmployee(employee.id).subscribe({next:()=>{this.employeeAccountBusy=false;this.loadEmployees();this.ok('Przywrócono użytkownika z archiwum.');},error:error=>this.failEmployeeAction(error)});}

  setEmployeeTableAccess(tableId:string, allowed:boolean){
    this.employeeTableOverrides.set(tableId,allowed);
    const selected=new Set(this.employeeDraft.tableIds);
    if(allowed)selected.add(tableId);
    else{
      selected.delete(tableId);
      const columns={...this.employeeColumnDraft};
      delete columns[tableId];
      this.employeeColumnDraft=columns;
    }
    this.employeeDraft.tableIds=[...selected];
  }
  employeeColumnChecked(tableId:string,columnName:string){if(!(this.employeeDraft.tableIds||[]).includes(tableId))return false;const explicit=this.employeeColumnDraft[tableId];return explicit===undefined||explicit.includes(columnName);}
  setEmployeeColumnAccess(tableId:string,columnName:string,checked:boolean){const table=this.tables.find(item=>item.id===tableId);if(!table)return;const existing=this.employeeColumnDraft[tableId]??table.columns.map(column=>column.name);const values=checked?[...new Set([...existing,columnName])]:existing.filter(name=>name!==columnName);const next={...this.employeeColumnDraft};if(values.length===table.columns.length)delete next[tableId];else next[tableId]=values;this.employeeColumnDraft=next;}
  employeeColumnSummary(tableId:string){const table=this.tables.find(item=>item.id===tableId);if(!table)return 'Brak kolumn';const explicit=this.employeeColumnDraft[tableId];return explicit===undefined?'Wszystkie kolumny':`${explicit.length} z ${table.columns.length} kolumn`;}
  private failEmployeeAction(error:unknown){
    this.employeeAccountBusy=false;
    this.fail(error);
  }

  // Edycja istniejącego konta wymaga potwierdzenia porównania w ostatnim kroku kreatora.
  saveEmployee(){
    if(this.employeeAccountBusy||this.modal!=='employee'||this.employeePanel!=='review'||!this.validateEmployeeProfile())return;
    if(this.editingEmployeeId&&!this.employeeEditConfirmed)return;
    let permissions:string[];
    try{permissions=JSON.parse(this.employeeDraft.permissionsJson||'[]');}
    catch{
      this.employeeStepIndex=this.employeeSteps.findIndex(step=>step.id==='permissions');
      this.fail({error:{message:'Ustawienia uprawnień są nieprawidłowe.'}});
      return;
    }
    const body={
      firstName:this.employeeDraft.firstName?.trim()||'',lastName:this.employeeDraft.lastName?.trim()||'',
      department:this.employeeDraft.department?.trim()||'',position:this.employeeDraft.position?.trim()||'',
      description:this.employeeDraft.description?.trim()||'',extraFields:this.employeeDraft.extraFields||'{}',
      tableIds:this.employeeDraft.tableIds||[],tableColumns:this.employeeColumnDraft,permissions,
      workgroupId:this.employeeDraft.workgroupId??null
    };
    this.employeeAccountBusy=true;
    if(this.editingEmployeeId){
      this.api.updateEmployee(this.editingEmployeeId,body).subscribe({
        next:()=>this.finishEmployeeSave('Dane użytkownika i uprawnienia zostały zapisane.'),
        error:error=>this.failEmployeeAction(error)
      });
    }else{
      this.api.addEmployee(body).subscribe({
        next:result=>{
          this.accountHandoff=result.handoff;
          this.finishEmployeeSave('Dodano użytkownika.');
        },
        error:error=>this.failEmployeeAction(error)
      });
    }
  }

  private finishEmployeeSave(message:string){
    this.employeeAccountBusy=false;
    this.modal='';
    this.loadEmployees();
    this.ok(message);
  }

  loadAudit(){
    const request=++this.auditRequest;
    this.auditLoading=true;
    this.auditLoadError='';
    this.api.auditPreview(this.auditFrom,this.auditTo,this.auditSearch,'',{
      operation:this.auditOperation,tableName:this.auditTableFilter,descending:this.auditNewestFirst
    }).subscribe({
      next:rows=>{
        if(request!==this.auditRequest)return;
        this.auditRows=rows;
        this.auditOperations=[...new Set([...this.auditOperations,...rows.map(item=>item.operation)])].sort();
        this.activityDays=buildActivityDays(rows,this.auditNewestFirst);
        this.auditLoading=false;
      },
      error:error=>{
        if(request!==this.auditRequest)return;
        this.auditLoading=false;
        this.auditLoadError=this.requestMessage(error,'Nie udało się wczytać dziennika.');
      }
    });
  }
  simulateUserAccess(event:AuditItem){if(!event.employeeId)return;this.simulatingAccess=true;this.simulatedAccess=null;this.api.simulateAccess(event.employeeId).subscribe({next:value=>{this.simulatedAccess=value;this.simulatingAccess=false;this.modal='simulateAccess';},error:e=>{this.simulatingAccess=false;this.fail(e);}});}
  copy(value:unknown){
    if(isTutorialPreview){this.ok('Przećwiczono kopiowanie wartości.');return;}
    navigator.clipboard.writeText(String(value??''));
    this.ok('Wartość skopiowana.');
  }
  cellType(type:string){return type==='CHOICE'?'choice':inputTypeFor(type);}
  track(_index:number,item:Column){return item.name;}
}
