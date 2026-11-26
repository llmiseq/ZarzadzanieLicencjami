import { WorkgroupExportComponent } from './workgroup-export.component';
import { appPreferences, tutorialPreviewView } from './tutorial-preview';
import { Component, Input, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeUrl } from '@angular/platform-browser';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../environments/environment';
import { ManagedTable } from './models';
import { documentErrorMessage, downloadDocument, requirePdf } from './document-response';

interface SavedView {id:string;name:string;search:string;sort:string;descending:boolean;filters:{column:string;operator:string;value:string}[];filterLogic:'AND'|'OR';visibleColumns:string[]|null;showOnlyActive:boolean;pageSize:number;}
interface GeneralSettings { locationName:string; timeZoneId:string; choices:{locationName:string;timeZoneId:string}[]; }

@Component({
  selector:'zl-reports', standalone:true, imports:[CommonModule,FormsModule,WorkgroupExportComponent],
  templateUrl:'./reports.component.html', styleUrls:['./reports.component.css']
})
// Kreator utrzymuje ustawienia pliku oraz zapisane widoki osobno dla tabeli i konta.
export class ReportsComponent implements OnInit,OnDestroy {
  @Input() tables:ManagedTable[]=[];
  @Input() initialId='';
  @Input() isAdmin=false;
  @Input() identity='';
  @Input() employeeId='';
  @Input() permissions:string[]=[];
  private http=inject(HttpClient);
  private sanitizer=inject(DomSanitizer);
  private url=environment.apiUrl+'/reports';
  source?:ManagedTable;
  recentTableIds:string[]=[];
  mode:'csv'|'pdf'|'expert'|'audit'='pdf';
  section:'choose'|'data-modes'|'audit-modes'|'data-config'|'audit-config'|'group-members'='choose';
  auditMode:'all'|'range'|'review'='all';
  auditSearch='';
  auditEmployeeId='';
  auditOperation='';
  auditTableFilter='';
  auditSortBy:'createdAt'|'actor'|'operation'|'tableName'='createdAt';
  auditDescending=true;
  readonly auditOperations=['READ','SEARCH','ROW_CREATE','ROW_UPDATE','ROW_DELETE','ROW_ARCHIVE_BATCH','TABLE_ARCHIVE','TABLE_RESTORE','ROW_BUFFER_RESTORE','EXPORT','AUDIT_EXPORT','AUDIT_PDF_EXPORT','WORKGROUP_MEMBERS_EXPORT','ACCESS_DENIED','EMPLOYEE_CREATE','EMPLOYEE_ACCESS_CHANGE','EMPLOYEE_CREDENTIAL_RESET','EMPLOYEE_RECOVERY_RENEW','EMPLOYEE_ARCHIVE','EMPLOYEE_RESTORE','EMPLOYEE_DELETE','PASSWORD_RESET_REQUEST_CREATED','PASSWORD_RESET_REQUEST_HANDLED','PASSWORD_RESET_REQUEST_REJECTED','SUPPORT_MODULE_SETTING_CHANGE','SUPPORT_TICKET_CREATE','SUPPORT_MESSAGE_REPLY','SUPPORT_TICKET_STATE','TABLE_CREATE','TABLE_DELETE','SCHEMA_ADD_COLUMN','SCHEMA_DROP_COLUMN','SCHEMA_CHANGE_TYPE','SCHEMA_RENAME_COLUMN','SCHEMA_REORDER_COLUMNS','SCHEMA_COLUMN_PROPERTIES'];
  auditPreview:{id:number;createdAt:string;employeeId:string|null;actor:string;department:string|null;operation:string;tableName:string|null;details:string}[]=[];
  auditPreviewLoaded=false;
  filters:{column:string;operator:string;value:string}[]=[];
  savedViews:SavedView[]=[];
  selectedSavedViewId='';
  savedViewsOpen=false;
  renamingExportViewId='';
  renamedExportViewName='';
  logic:'AND'|'OR'='AND';
  showHeaders=true;
  includeResources=false;
  orientation:'landscape'|'portrait'='landscape';
  paper:'A4'|'A3'='A4';
  locationName='Warszawa';
  timeZoneId='Europe/Warsaw';
  reportDateTimeLocal='';
  private reportDateTouched=false;
  target?:ManagedTable;
  fields:string[]=[];
  extra:string[]=[];
  left='';
  right='';
  title='';
  expert=false;
  busy=false;
  message='';
  previewUrl:SafeUrl|null=null;
  previewFileName='raport.pdf';
  onlyCurrent=true;
  activeColumnName='';
  selectIndividualRecords=false;
  candidateRows:Record<string,unknown>[]=[];
  candidateTotal=0;
  candidatePage=1;
  selectedKeys:string[]=[];
  private selectionAnchor=-1;
  private selectionModifiers={shift:false,add:false};
  private previewObjectUrl='';
  private previewBlob:Blob|null=null;
  auditFrom='';
  auditTo='';
  ngOnInit(){
    if(this.isAdmin&&tutorialPreviewView==='group-export')this.section='group-members';
    try { this.recentTableIds=JSON.parse(appPreferences.getItem('zl-recent-report-tables')||'[]').filter((id:unknown)=>typeof id==='string'); } catch { this.recentTableIds=[]; }
    this.choose(this.initialId);
    this.http.get<GeneralSettings>(environment.apiUrl+'/settings/general').subscribe({next:settings=>{
      this.locationName=settings.locationName;this.timeZoneId=settings.timeZoneId;
      if(!this.reportDateTouched)this.reportDateTimeLocal=this.currentDateInZone(settings.timeZoneId);
    },error:()=>{this.locationName='Warszawa';this.timeZoneId='Europe/Warsaw';if(!this.reportDateTouched)this.reportDateTimeLocal=this.currentDateInZone(this.timeZoneId);this.message='Nie udało się pobrać strefy czasowej. Użyto Warszawy.';}});
  }
  ngOnDestroy(){this.closePdfPreview();}
  formatAuditPreviewDate(value:string){const date=new Date(value);return Number.isNaN(date.getTime())?value:new Intl.DateTimeFormat('pl-PL',{timeZone:this.timeZoneId,day:'2-digit',month:'2-digit',year:'numeric',hour:'2-digit',minute:'2-digit'}).format(date);}
  get filteredTables(){return this.tables.filter(t=>!this.recentTableIds.includes(t.id));}
  get recentTables(){return this.recentTableIds.map(id=>this.tables.find(t=>t.id===id)).filter((t):t is ManagedTable=>!!t);}
  get filteredTargetTables(){return this.tables.filter(t=>t.id!==this.source?.id&&!this.recentTableIds.includes(t.id));}
  rememberTable(table:ManagedTable|undefined){if(!table)return;this.recentTableIds=[table.id,...this.recentTableIds.filter(item=>item!==table.id)].slice(0,5);appPreferences.setItem('zl-recent-report-tables',JSON.stringify(this.recentTableIds));}
  private currentDateInZone(timeZone:string){
    const parts=new Intl.DateTimeFormat('en-CA',{timeZone,year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',hourCycle:'h23'}).formatToParts(new Date());
    const get=(type:string)=>parts.find(part=>part.type===type)?.value||'00';
    return `${get('year')}-${get('month')}-${get('day')}T${get('hour')}:${get('minute')}`;
  }
  setReportDate(value:string){this.reportDateTimeLocal=value;this.reportDateTouched=true;}
  choose(id:string){
    this.source=this.tables.find(t=>t.id===id) ?? this.tables[0];
    this.activeColumnName='';
    if(this.source){const sourceId=this.source.id;this.http.get<{activeColumnName:string|null}>(`${environment.apiUrl}/tables/${sourceId}/view-settings`).subscribe({next:settings=>{if(this.source?.id===sourceId)this.activeColumnName=settings.activeColumnName||this.source.columns.find(column=>column.dataType==='BOOLEAN'&&['czy_aktualne','is_current','active','is_active','aktywne'].includes(column.name.toLocaleLowerCase()))?.name||'';},error:()=>{if(this.source?.id===sourceId)this.activeColumnName=this.source.columns.find(column=>column.dataType==='BOOLEAN'&&['czy_aktualne','is_current','active','is_active','aktywne'].includes(column.name.toLocaleLowerCase()))?.name||'';}});}
    this.rememberTable(this.source);
    this.loadSavedViews();
    this.selectedSavedViewId='';
    this.fields=this.source?.columns.slice(0,4).map(c=>c.name) ?? [];
    this.title='Raport bieżący z tabeli '+(this.source?.name ?? '');
    this.target=undefined; this.left=''; this.right=''; this.extra=[]; this.expert=false; this.filters=[]; this.logic='AND'; this.onlyCurrent=true;
    this.selectIndividualRecords=false;this.candidateRows=[];this.candidateTotal=0;this.candidatePage=1;this.selectedKeys=[];this.selectionAnchor=-1;
  }
  // Widoki eksportu współdzielą lokalny magazyn z przeglądaniem tabel.
  private savedViewKey(){return this.source?`zl-saved-views:${this.isAdmin?'Admin':'User'}:${this.employeeId||this.identity}:${this.source.id}`:'';}
  loadSavedViews(){try{this.savedViews=JSON.parse(appPreferences.getItem(this.savedViewKey())||'[]');}catch{this.savedViews=[];}}
  openExportViews(){this.loadSavedViews();this.savedViewsOpen=true;}
  closeExportViews(){
    this.savedViewsOpen=false;
    this.cancelExportViewRename();
  }
  chooseExportView(id:string){this.applySavedView(id);this.closeExportViews();}
  get selectedExportViewName(){return this.savedViews.find(view=>view.id===this.selectedSavedViewId)?.name||'Bieżący układ';}
  applySavedView(id:string){const view=this.savedViews.find(item=>item.id===id);if(!view)return;this.selectedSavedViewId=id;this.filters=structuredClone(view.filters||[]);this.logic=view.filterLogic||'AND';this.onlyCurrent=view.showOnlyActive;this.fields=(view.visibleColumns||[]).filter(name=>this.source?.columns.some(column=>column.name===name));this.auditSearch=view.search||'';this.auditSortBy=(['createdAt','actor','operation','tableName'].includes(view.sort)?view.sort:'createdAt') as typeof this.auditSortBy;this.auditDescending=view.descending;}
  saveExportView(){
    if(!this.source)return;
    const name=window.prompt('Nazwa zapisanego widoku:');
    if(!name?.trim())return;
    const view:SavedView={id:crypto.randomUUID(),name:name.trim().slice(0,80),search:this.auditSearch,sort:this.auditSortBy,descending:this.auditDescending,filters:structuredClone(this.filters),filterLogic:this.logic,visibleColumns:[...this.fields],showOnlyActive:this.onlyCurrent,pageSize:100};
    this.savedViews=[...this.savedViews,view];
    this.selectedSavedViewId=view.id;
    appPreferences.setItem(this.savedViewKey(),JSON.stringify(this.savedViews));
  }
  startExportViewRename(view:SavedView){
    this.renamingExportViewId=view.id;
    this.renamedExportViewName=view.name;
  }

  cancelExportViewRename(){
    this.renamingExportViewId='';
    this.renamedExportViewName='';
  }

  renameExportView(){
    const name=this.renamedExportViewName.trim().slice(0,80);
    if(!this.source||!name||!this.renamingExportViewId)return;
    // Zmieniamy tylko nazwę, aby zachować ustawienia i identyfikator widoku.
    this.savedViews=this.savedViews.map(view=>
      view.id===this.renamingExportViewId?{...view,name}:view
    );
    appPreferences.setItem(this.savedViewKey(),JSON.stringify(this.savedViews));
    this.cancelExportViewRename();
  }

  deleteExportView(view:SavedView){
    if(!confirm(`Usunąć widok „${view.name}”?`))return;
    this.savedViews=this.savedViews.filter(item=>item.id!==view.id);
    appPreferences.setItem(this.savedViewKey(),JSON.stringify(this.savedViews));
    if(this.selectedSavedViewId===view.id)this.selectedSavedViewId='';
    if(this.renamingExportViewId===view.id)this.cancelExportViewRename();
  }
  chooseTarget(id:string){
    this.target=this.tables.find(t=>t.id===id);
    this.rememberTable(this.target);
    this.right=''; this.extra=[];
  }
  setMode(mode:'csv'|'pdf'|'expert'|'audit'){
    this.mode=mode;
    this.expert=mode==='expert';
    this.section='data-config';
  }
  has(permission:string){return this.isAdmin||this.permissions.includes(permission);}
  get canUseDataExport(){return ['export.csv','export.pdf','export.expert'].some(permission=>this.has(permission));}
  chooseCategory(category:'data'|'audit'){this.section=category==='data'?'data-modes':'audit-modes';}
  setAuditMode(mode:'all'|'range'|'review'){this.auditMode=mode;this.section='audit-config';if(mode==='review')this.previewAudit();}
  previewAudit(){this.auditPreviewLoaded=false;const params:Record<string,string>={sortBy:this.auditSortBy,descending:String(this.auditDescending)};if(this.auditFrom)params['from']=this.auditFrom;if(this.auditTo)params['to']=this.auditTo;if(this.auditSearch.trim())params['search']=this.auditSearch.trim();if(this.auditEmployeeId.trim())params['employeeId']=this.auditEmployeeId.trim();if(this.auditOperation)params['operation']=this.auditOperation;if(this.auditTableFilter.trim())params['tableName']=this.auditTableFilter.trim();this.http.get<typeof this.auditPreview>(`${environment.apiUrl}/admin/audit/preview`,{params}).subscribe({next:rows=>{this.auditPreview=rows;this.auditPreviewLoaded=true;},error:()=>{this.auditPreview=[];this.auditPreviewLoaded=true;this.message='Nie udało się wczytać podglądu dziennika.';}});}
  isActiveColumn(column:{name:string;dataType:string}){return column.dataType==='BOOLEAN'&&(column.name===this.activeColumnName||['czy_aktualne','is_current','active','is_active','aktywne'].includes(column.name.toLocaleLowerCase()));}
  get selectionKeyColumn(){return this.source?.columns.find(column=>column.isPrimaryKey);}
  setIndividualSelection(enabled:boolean){this.selectIndividualRecords=enabled;this.selectedKeys=[];this.candidatePage=1;this.selectionAnchor=-1;if(enabled)this.loadCandidateRows();}
  loadCandidateRows(){if(!this.source||!this.selectionKeyColumn)return;const filters=this.filters.filter(f=>f.column&&((f.operator==='isEmpty'||f.operator==='isNotEmpty')||f.value.trim())).map(f=>({column:f.column,operator:f.operator,value:f.value}));if(this.onlyCurrent&&this.activeColumnName&&!filters.some(f=>f.column===this.activeColumnName&&f.operator==='systemActive'))filters.push({column:this.activeColumnName,operator:'systemActive',value:'true'});const params=new URLSearchParams({page:String(this.candidatePage),pageSize:'100',includeInactive:'true',filterLogic:this.logic});if(filters.length)params.set('filters',JSON.stringify(filters));this.http.get<{items:Record<string,unknown>[];total:number}>(`${environment.apiUrl}/tables/${this.source.id}/rows?${params}`).subscribe({next:result=>{this.candidateRows=result.items;this.candidateTotal=result.total;},error:()=>{this.candidateRows=[];this.candidateTotal=0;this.message='Nie udało się wczytać rekordów do wyboru.';}});}
  candidateKey(row:Record<string,unknown>){const column=this.selectionKeyColumn;return column?String(row[column.name]??''):'';}
  candidateSelected(row:Record<string,unknown>){return this.selectedKeys.includes(this.candidateKey(row));}
  rememberSelectionModifiers(event:MouseEvent){this.selectionModifiers={shift:event.shiftKey,add:event.ctrlKey||event.metaKey};}
  selectCandidate(event:Event,row:Record<string,unknown>){const input=event.target as HTMLInputElement;const key=this.candidateKey(row),modifiers=this.selectionModifiers;this.selectionModifiers={shift:false,add:false};if(!key)return;const index=this.candidateRows.indexOf(row);if(modifiers.shift&&this.selectionAnchor>=0){const start=Math.min(index,this.selectionAnchor),end=Math.max(index,this.selectionAnchor),keys=this.candidateRows.slice(start,end+1).map(item=>this.candidateKey(item)).filter(Boolean),set=new Set(this.selectedKeys);for(const value of keys)input.checked?set.add(value):set.delete(value);this.selectedKeys=[...set];}else if(modifiers.add){this.selectedKeys=input.checked?[...new Set([...this.selectedKeys,key])]:this.selectedKeys.filter(value=>value!==key);this.selectionAnchor=index;}else{this.selectedKeys=input.checked?[key]:[];this.selectionAnchor=index;}}
  get candidatePageCount(){return Math.max(1,Math.ceil(this.candidateTotal/100));}
  changeCandidatePage(delta:number){const next=this.candidatePage+delta;if(next<1||next>this.candidatePageCount)return;this.candidatePage=next;this.selectionAnchor=-1;this.loadCandidateRows();}
  get keys(){
    const type=this.source?.columns.find(c=>c.name===this.left)?.dataType;
    return this.target?.columns.filter(c=>c.dataType===type&&(c.isUnique||c.isPrimaryKey)) ?? [];
  }
  toggle(fields:string[],name:string){
    const i=fields.indexOf(name);
    if(i<0) fields.push(name); else fields.splice(i,1);
  }
  get valid(){
    return this.title.trim() && !!this.reportDateTimeLocal && this.fields.length && this.fields.length+(this.expert?this.extra.length:0)<=50 &&
      (!this.expert || (this.target && this.keys.some(c=>c.name===this.right) && this.extra.length)) &&
      (!this.selectIndividualRecords || (this.selectionKeyColumn && this.selectedKeys.length>0));
  }
  operators(filter:{column:string}){
    const type=this.source?.columns.find(c=>c.name===filter.column)?.dataType;
    const text=type==='TEXT'||type==='VARCHAR'||type==='RESOURCE';
    const numeric=['INTEGER','BIGINT','DECIMAL','NUMERIC','DOUBLE PRECISION','DATE','TIME','TIMESTAMP'].includes(type||'');
    return [{value:'eq',label:'jest równe'},{value:'neq',label:'nie jest równe'},...(text?[{value:'contains',label:'zawiera'}]:[]),...(numeric?[{value:'gt',label:'większe od'},{value:'gte',label:'większe lub równe'},{value:'lt',label:'mniejsze od'},{value:'lte',label:'mniejsze lub równe'}]:[]),{value:'isEmpty',label:'jest puste'},{value:'isNotEmpty',label:'nie jest puste'}];
  }
  filterInputType(filter:{column:string}){
    const type=this.source?.columns.find(column=>column.name===filter.column)?.dataType;
    if(type==='DATE')return 'date';
    if(type==='TIME')return 'time';
    if(type==='TIMESTAMP')return 'datetime-local';
    if(type==='BOOLEAN')return 'checkbox';
    if(['INTEGER','BIGINT','DECIMAL','NUMERIC','DOUBLE PRECISION'].includes(type||''))return 'number';
    return 'text';
  }
  quickCsv(){
    if(!this.source)return;
    const params=new URLSearchParams({includeInactive:String(!this.onlyCurrent),onlyCurrent:String(this.onlyCurrent),filterLogic:this.logic});
    if(this.filters.length)params.set('filters',JSON.stringify(this.filters.filter(f=>f.column&&((f.operator==='isEmpty'||f.operator==='isNotEmpty')||f.value.trim())).map(f=>({column:f.column,operator:f.operator,value:f.value}))));
    this.http.get(`${environment.apiUrl}/tables/${this.source.id}/export?${params}`,{responseType:'blob'}).subscribe({next:blob=>{const a=document.createElement('a');a.href=URL.createObjectURL(blob);a.download=this.source!.name+'.csv';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),10000);},error:()=>this.message='Nie udało się pobrać pliku CSV. Sprawdź warunki filtrowania.'});
  }
  exportAudit(){
    if(!this.has('archive.logs'))return;
    const params=new URLSearchParams();if(this.auditMode==='range'||this.auditMode==='review'){if(this.auditFrom)params.set('from',this.auditFrom);if(this.auditTo)params.set('to',this.auditTo);}if(this.auditMode==='review'&&this.auditSearch.trim())params.set('search',this.auditSearch.trim());if(this.auditMode==='review'&&this.auditEmployeeId.trim())params.set('employeeId',this.auditEmployeeId.trim());if(this.auditMode==='review'&&this.auditOperation)params.set('operation',this.auditOperation);if(this.auditMode==='review'&&this.auditTableFilter.trim())params.set('tableName',this.auditTableFilter.trim());
    this.http.get(`${environment.apiUrl}/admin/audit/export?${params}`,{responseType:'blob'}).subscribe({next:blob=>this.saveBlob(blob,'dziennik-zdarzen.csv'),error:async(error)=>this.message=await documentErrorMessage(error,'Nie udało się wyeksportować dziennika.')});
  }
  async exportAuditPdf(){if(!this.has('archive.logs')||this.busy)return;const params=new URLSearchParams();if(this.auditMode==='range'||this.auditMode==='review'){if(this.auditFrom)params.set('from',this.auditFrom);if(this.auditTo)params.set('to',this.auditTo);}if(this.auditMode==='review'&&this.auditSearch.trim())params.set('search',this.auditSearch.trim());if(this.auditMode==='review'&&this.auditEmployeeId.trim())params.set('employeeId',this.auditEmployeeId.trim());if(this.auditMode==='review'&&this.auditOperation)params.set('operation',this.auditOperation);if(this.auditMode==='review'&&this.auditTableFilter.trim())params.set('tableName',this.auditTableFilter.trim());this.busy=true;
    this.message='';
    try{
      const response=await firstValueFrom(this.http.get(`${environment.apiUrl}/admin/audit/export/pdf?${params}`,{responseType:'blob'}));
      await this.showPdf(response,'dziennik-zdarzen.pdf');
      this.title='Dziennik zdarzeń';
      this.message='Raport dziennika zapisano w archiwum dokumentów.';
    }catch(error){this.message=await documentErrorMessage(error,'Nie udało się utworzyć PDF dziennika.');}
    finally{this.busy=false;}
  }
  private saveBlob(blob:Blob,name:string){downloadDocument(blob,name);}
  private async showPdf(response:Blob,fileName:string){
    const pdf=await requirePdf(response);
    this.closePdfPreview();
    this.previewBlob=pdf;
    this.previewObjectUrl=URL.createObjectURL(pdf);
    this.previewUrl=this.sanitizer.bypassSecurityTrustUrl(this.previewObjectUrl);
    this.previewFileName=fileName;
  }
  async create(){
    if(!this.valid||this.busy)return;
    this.message=''; this.busy=true;
    try {
      const pdf=await firstValueFrom(this.http.post(this.url,{
        tableId:this.source?.id,title:this.title,columns:this.fields,
        join:this.expert?{tableId:this.target?.id,sourceKey:this.left,targetKey:this.right,columns:this.extra}:null,
        filters:this.filters.filter(f=>f.column&&((f.operator==='isEmpty'||f.operator==='isNotEmpty')||f.value.trim())),
        filterLogic:this.logic,showHeaders:this.showHeaders,orientation:this.orientation,paper:this.paper,reportDateTimeLocal:this.reportDateTimeLocal,includeResources:this.includeResources,onlyCurrent:this.onlyCurrent,selectedKeys:this.selectIndividualRecords?this.selectedKeys:[]
      },{responseType:'blob'}));
      await this.showPdf(pdf,'raport-'+(this.source?.name||'danych')+'.pdf');
      this.message=this.isAdmin?'Raport zapisano w archiwum.':'Raport utworzono. Archiwum jest dostępne dla administratora.';
    } catch(error){this.message=await documentErrorMessage(error,'Nie udało się wygenerować dokumentu.');}
    finally{this.busy=false;}
  }
  downloadPreview(){if(this.previewBlob)this.saveBlob(this.previewBlob,this.previewFileName);}
  openPreviewInTab(){if(this.previewObjectUrl)window.open(this.previewObjectUrl,'_blank','noopener,noreferrer');}
  closePdfPreview(){this.previewUrl=null;this.previewBlob=null;if(this.previewObjectUrl){URL.revokeObjectURL(this.previewObjectUrl);this.previewObjectUrl='';}}
}
