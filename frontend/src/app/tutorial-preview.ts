import { HttpErrorResponse, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import type { Column, Employee, ManagedTable, TableViewSettings } from './models';

export const tutorialPreviewPath = '/tutorial-preview';
const previewParams = new URLSearchParams(window.location.search);
export const isTutorialPreview = window.location.pathname === tutorialPreviewPath && window.parent !== window;
export const tutorialPreviewView = isTutorialPreview ? previewParams.get('view') : null;
// Parametry wejściowe ustawiają widoczność atrapy. API produkcyjne uwierzytelnia własną sesję.
const isDemoAdmin = previewParams.get('role') === 'admin';
const previewHasTables = previewParams.get('tables') === '1';
const hiddenAtStart = previewParams.getAll('hidden');
const supportAtStart = previewParams.get('support') === '1';
const resetsAtStart = previewParams.get('resets') === '1';
const employeeArchiveAtStart = previewParams.get('employeeArchive') === '1';

const temporaryPreferences = new Map<string, string>();
if (isTutorialPreview && previewParams.get('theme') === 'dark') temporaryPreferences.set('zl-theme','dark');
export const appPreferences = {
  getItem(key: string) {
    return isTutorialPreview ? temporaryPreferences.get(key) ?? null : window.localStorage.getItem(key);
  },
  setItem(key: string, value: string) {
    if (isTutorialPreview) temporaryPreferences.set(key, value);
    else window.localStorage.setItem(key, value);
  }
};

const tableId = 'tutorial-licenses';
const columns: Column[] = [
  {name:'id',dataType:'BIGINT',isPrimaryKey:true,isAutoIncrement:true,isNullable:false,isUnique:true},
  ...[['nazwa','VARCHAR'],['numer','VARCHAR'],['wazna_do','DATE'],['czy_aktualne','BOOLEAN']]
    .map(([name,dataType])=>({name,dataType,isPrimaryKey:false,isAutoIncrement:false,isNullable:true,isUnique:false}))
];
const tables: ManagedTable[] = [{id:tableId,name:'Rejestr licencji',description:'Przykładowy rejestr licencji.',columns}];
// Zapasowa tabela pozwala przećwiczyć przywrócenie od razu po otwarciu lekcji.
const archivedTables = new Map<string, {table:ManagedTable; date:string}>();
if (isDemoAdmin && tutorialPreviewView==='table-archive') {
  archivedTables.set('tutorial-old-licenses', {
    table:{id:'tutorial-old-licenses',name:'Rejestr poprzednich licencji',description:'Przykładowa tabela w archiwum.',columns},
    date:'2026-11-25T09:00:00Z'
  });
}
const hideTableDemo = !previewHasTables && tutorialPreviewView!=='table-archive' && tutorialPreviewView!=='workgroups';
const rows: Record<string,unknown>[] = [
  {id:1,nazwa:'Licencja biurowa',numer:'LIC-014',wazna_do:'2027-03-15',czy_aktualne:true},
  {id:2,nazwa:'Licencja serwisowa',numer:'LIC-028',wazna_do:'2027-04-20',czy_aktualne:true},
  {id:3,nazwa:'Licencja raportowa',numer:'LIC-036',wazna_do:'2027-06-30',czy_aktualne:false}
];
const employees: Employee[] = [{
  id:'tutorial-employee', firstName:'Anna', lastName:'Nowak', login:'annanowak',
  department:'Serwis', position:'Specjalistka', description:'Konto w przykładowym katalogu.', extraFields:'{}',
  permissionsJson:'["records.edit","export.csv"]', grants:[{managedTableId:tableId}]
}];
type DemoWorkgroup = {
  id:string; name:string; description:string; hiddenModules:string[]; supportEnabled:boolean; memberCount:number;
};
const demoWorkgroups:DemoWorkgroup[] = [{
  id:'tutorial-group',name:'Serwis',description:'Przykładowa grupa',hiddenModules:[],supportEnabled:true,memberCount:0
}];
if (isDemoAdmin&&tutorialPreviewView==='group-export') {
  employees[0].workgroupId=demoWorkgroups[0].id;
  demoWorkgroups[0].memberCount=1;
}

const viewSettings: TableViewSettings = {
  activeColumnName:null, activeOnlyByDefault:false, visibleColumns:columns.map(column=>column.name), historyRelations:[]
};

// Każda ramka samouczka ma własne dane. Odświeżenie ćwiczenia je resetuje.
const demoTopics = [{name:'Dostęp do danych',enabled:true},{name:'Pytanie o raport',enabled:true}];
const moduleSettings = {
  enabled:supportAtStart, passwordResetRequestsEnabled:resetsAtStart, employeeArchiveEnabled:employeeArchiveAtStart,
  hiddenModules:[...hiddenAtStart], maxAccounts:null, archiveRetentionDays:180, topics:demoTopics
};
type DemoMessage = {id:string; body:string; createdAt:string; author:string; isAdmin:boolean};
type DemoTicket = {
  id:string; subject:string; topic:string; status:string; stateReason:string|null;
  isFlagged:boolean; createdBy:string; createdAt:string; updatedAt:string; messages:DemoMessage[];
};
const ticketTime = '2026-11-25T09:00:00Z';
const tickets:DemoTicket[] = [{
  id:'demo-ticket', subject:'Brakuje mi dostępu do raportu', topic:demoTopics[0].name,
  status:'open', stateReason:null, isFlagged:false, createdBy:'Anna Nowak',
  createdAt:ticketTime, updatedAt:ticketTime,
  messages:[{id:'demo-message',body:'Czy mogę dostać dostęp do eksportu rejestru licencji?',createdAt:ticketTime,author:'Anna Nowak',isAdmin:false}]
}];
const pendingResets = [{id:'demo-reset',employeeId:employees[0].id,employeeName:'Anna Nowak',login:'annanowak',createdAt:ticketTime}];
const resetHistory:Record<string,unknown>[] = [];
const archivedEmployees:Employee[] = [];

function sessionDeadlines() {
  const now=Date.now();
  return {serverNow:new Date(now).toISOString(), idleExpiresAt:new Date(now+600_000).toISOString(),
    expiresAt:new Date(now+3_600_000).toISOString(), otpEnabled:false, requireOtp:false};
}

// The preview never forwards HttpClient requests, including routes without sample data.
export const tutorialPreviewApi: HttpInterceptorFn = request => {
  const path=new URL(request.url,window.location.origin).pathname;
  const respond=(body:unknown)=>of(new HttpResponse({body:structuredClone(body)}));
  const ticketRoute=path.match(/\/support\/tickets\/([^/]+)(\/messages)?$/);
  const ticket=ticketRoute&&tickets.find(item=>item.id===ticketRoute[1]);
  const now=new Date().toISOString();
  const forbidden=()=>throwError(()=>new HttpErrorResponse({status:403,error:{message:'Ta funkcja jest niedostępna w ćwiczeniu.'}}));
  if(!isDemoAdmin&&(path.includes('/admin/workgroups')||path.includes('/admin/employees')||path.includes('/auth/employees')
      ||path.includes('/admin/password-reset-requests')||path.endsWith('/support/settings')))return forbidden();
  if(!moduleSettings.enabled&&(path.endsWith('/support/tickets')||ticketRoute))return forbidden();
  if (request.method==='POST'&&path.endsWith('/auth/activity')) return respond(sessionDeadlines());
  if (request.method!=='GET') {
    if (isDemoAdmin&&(request.method==='POST'||request.method==='PUT')&&path.includes('/admin/workgroups')) {
      const draft=request.body as Omit<DemoWorkgroup,'id'|'memberCount'>;
      const id=request.method==='PUT'?path.split('/').at(-1)!:'tutorial-group-'+(demoWorkgroups.length+1);
      const group={...draft,id,memberCount:employees.filter(employee=>employee.workgroupId===id).length};
      const index=demoWorkgroups.findIndex(item=>item.id===group.id);
      if(index===-1)demoWorkgroups.push(group);
      else demoWorkgroups[index]=group;
      return respond(group);
    }
    const employeeEdit=path.match(/\/admin\/employees\/([^/]+)$/);
    if(isDemoAdmin&&request.method==='PUT'&&employeeEdit){
      const employee=employees.find(item=>item.id===employeeEdit[1]);
      if(!employee)return respond(null);
      const input=request.body as Partial<Employee> & {permissions:string[];tableColumns:Record<string,string[]>};
      Object.assign(employee,input,{
        workgroupName:demoWorkgroups.find(group=>group.id===input.workgroupId)?.name??null,
        permissionsJson:JSON.stringify(input.permissions),
        grants:input.tableIds?.map(id=>({managedTableId:id,columnsJson:JSON.stringify(input.tableColumns[id]??null)}))??[]
      });
      for(const group of demoWorkgroups)group.memberCount=employees.filter(item=>item.workgroupId===group.id).length;
      return respond(null);
    }
    if (path.endsWith('/support/settings')&&request.method==='PUT'&&isDemoAdmin) {
      Object.assign(moduleSettings,request.body);
      // Ćwiczenie zapisuje własny stan, ale nie rozszerza widoczności względem konta otwierającego ramkę.
      moduleSettings.hiddenModules=[...new Set([...hiddenAtStart,...moduleSettings.hiddenModules])];
      moduleSettings.enabled&&=supportAtStart;
      moduleSettings.passwordResetRequestsEnabled&&=resetsAtStart;
      moduleSettings.employeeArchiveEnabled&&=employeeArchiveAtStart;
      return respond(null);
    }
    if (path.endsWith('/support/tickets')&&request.method==='POST') {
      const body=request.body as {subject:string;topic:string;message:string};
      const id=crypto.randomUUID();
      tickets.unshift({id,subject:body.subject,topic:body.topic,status:'open',stateReason:null,
        isFlagged:false,createdBy:'Anna Nowak',createdAt:now,updatedAt:now,
        messages:[{id,body:body.message,createdAt:now,author:'Anna Nowak',isAdmin:false}]});
      return respond({id});
    }
    if (ticket&&request.method==='PATCH'&&isDemoAdmin&&!ticketRoute?.[2]) {
      const update=request.body as {status:string;isFlagged:boolean;reason?:string};
      if(ticket.status!==update.status)ticket.stateReason=update.reason??null;
      ticket.status=update.status;
      ticket.isFlagged=update.isFlagged;
      ticket.updatedAt=now;
      return respond(null);
    }
    if (ticket&&request.method==='POST'&&ticketRoute?.[2]&&['open','in_progress'].includes(ticket.status)) {
      const {message}=request.body as {message:string};
      ticket.messages.push({id:crypto.randomUUID(),body:message,createdAt:now,
        author:isDemoAdmin?'Administrator':'Anna Nowak',isAdmin:isDemoAdmin});
      ticket.status=isDemoAdmin?'in_progress':'open';
      ticket.updatedAt=now;
      return respond(null);
    }
    if (isDemoAdmin&&request.method==='POST'&&path.endsWith('/auth/employees/tutorial-employee/reset')) {
      return respond({login:'annanowak',temporaryPassword:'Ćwiczenie-ZL-2026',recoveryCodes:['KOD-PRZYKŁADOWY'],
        expiresAt:new Date(Date.now()+86_400_000).toISOString()});
    }
    if (isDemoAdmin&&request.method==='POST'&&path.endsWith('/auth/employees/tutorial-employee/renew-recovery')) {
      return respond(null);
    }
    if (isDemoAdmin&&request.method==='POST'&&path.endsWith('/admin/password-reset-requests/demo-reset/resolve')) {
      const pending=pendingResets.shift();
      const {outcome,reason}=request.body as {outcome:string;reason:string};
      if(pending)resetHistory.unshift({...pending,outcome,resolutionReason:reason,resolvedAt:now,resolvedBy:'Administrator'});
      return respond(null);
    }
    const employeeAction=path.match(/\/admin\/employees\/([^/]+)\/(archive|restore|permanent)$/);
    if (isDemoAdmin&&employeeAction) {
      const [,id,action]=employeeAction;
      const source=action==='restore'?archivedEmployees:employees;
      const index=source.findIndex(employee=>employee.id===id);
      if(index!==-1){
        const [employee]=source.splice(index,1);
        if(action==='archive')archivedEmployees.push({...employee,archivedAt:now});
        if(action==='restore')employees.push(employee);
      }
      return respond(null);
    }
    const tableChange=path.match(/\/tables\/([^/]+)\/(archive|restore)$/);
    if (isDemoAdmin&&request.method==='POST'&&tableChange&&!hiddenAtStart.includes('archive')) {
      const [,id,action]=tableChange;
      if(action==='archive'){
        const index=tables.findIndex(table=>table.id===id);
        if(index!==-1){
          const [table]=tables.splice(index,1);
          archivedTables.set(id,{table,date:now});
        }
      }else{
        const archived=archivedTables.get(id);
        if(archived){tables.push(archived.table);archivedTables.delete(id);}
      }
      return respond(null);
    }
    if (path.endsWith('/personal-columns')&&request.method==='PUT') {
      viewSettings.personalVisibleColumns=request.body as string[];
      return respond(null);
    }
    if (path.endsWith('/personal-columns')&&request.method==='DELETE') {
      viewSettings.personalVisibleColumns=null;
      return respond(null);
    }
    const update=path.match(new RegExp(`/tables/${tableId}/rows/(\\d+)$`));
    if (request.method==='PUT'&&update) {
      const row=rows.find(item=>item['id']===Number(update[1]));
      if(row) { Object.assign(row,request.body); return respond(null); }
    }
    if (request.method==='POST'&&path.endsWith(`/tables/${tableId}/rows`)) {
      const id=rows.length+1;
      rows.push({...request.body as Record<string,unknown>,id});
      return respond({key:String(id)});
    }
    if (request.method==='PUT'&&path.endsWith('/auth/profile')) return respond(request.body);
    return throwError(()=>new HttpErrorResponse({status:405,error:{message:'Ta operacja jest niedostępna na danych przykładowych.'}}));
  }

  if (path.endsWith('/support/status')) {
    const {enabled,hiddenModules,passwordResetRequestsEnabled,employeeArchiveEnabled,topics}=moduleSettings;
    return respond({enabled,hiddenModules,passwordResetRequestsEnabled,employeeArchiveEnabled,
      topics:topics.filter(topic=>topic.enabled)});
  }
  if (path.endsWith('/support/settings')) return respond(moduleSettings);
  if (path.endsWith('/support/unread-count')) return respond({count:tickets.filter(item=>item.status==='open').length});
  if (path.endsWith('/support/tickets')) {
    const status=request.params.get('status')||'all';
    const topic=request.params.get('topic')||'all';
    if(request.params.get('groupId'))return respond([]);
    return respond(tickets.filter(item=>(status==='all'?item.status!=='archived':item.status===status)
      &&(topic==='all'||item.topic===topic)));
  }
  if (ticket) return respond(ticket);
  if (path.endsWith('/admin/employees/archive')) return respond(moduleSettings.employeeArchiveEnabled?archivedEmployees:[]);
  if (path.endsWith('/admin/password-reset-requests')) return respond(moduleSettings.passwordResetRequestsEnabled?pendingResets:[]);
  if (path.endsWith('/admin/password-reset-requests/history')) return respond(moduleSettings.passwordResetRequestsEnabled?resetHistory:[]);

  if (path.endsWith('/auth/session')) return respond({
    ...sessionDeadlines(), login:isDemoAdmin?'administrator':'annanowak',
    name:isDemoAdmin?'Administrator':'Anna Nowak', role:isDemoAdmin?'Admin':'User', employeeId:isDemoAdmin?null:'tutorial-employee'
  });
  if (path.endsWith('/access/me')) return respond({permissions:previewParams.getAll('permission'),isAdmin:false});
  if (path.endsWith('/settings/general')) return respond({
    timeZoneId:'Europe/Warsaw', locationName:'Warszawa', reportRetentionDays:null, auditRetentionDays:null,
    dataBufferDays:3, modificationBufferDays:3, choices:[{locationName:'Warszawa',timeZoneId:'Europe/Warsaw'}]
  });
  if (path.endsWith('/auth/session-policy')) return respond({idleMinutes:10,requireOtp:false});
  const memberExport=path.match(/\/admin\/workgroups\/([^/]+)\/members$/);
  if(memberExport){
    if(!isDemoAdmin||hiddenAtStart.includes('reports'))return forbidden();
    const group=demoWorkgroups.find(item=>item.id===memberExport[1]);
    if(!group)return respond({headers:[],rows:[],total:0});
    const labels:Record<string,string>={
      firstName:'Imię',lastName:'Nazwisko',department:'Dział',position:'Stanowisko',group:'Grupa pracownicza'
    };
    const keys=(request.params.get('columns')?.split(',')??Object.keys(labels))
      .filter(key=>Object.hasOwn(labels,key));
    const headers=keys.map(key=>labels[key]);
    const rows=employees.filter(employee=>employee.workgroupId===group.id).map(employee=>{
      const fields:Record<string,string>={firstName:employee.firstName,lastName:employee.lastName,
        department:employee.department,position:employee.position,group:group.name};
      return keys.map(key=>fields[key]);
    });
    if(request.params.get('download')==='true'){
      const csv=[headers,...rows].map(row=>row.map(cell=>'"'+cell.replaceAll('"','""')+'"').join(',')).join('\r\n');
      return respond(new Blob(['\uFEFF',csv],{type:'text/csv;charset=utf-8'}));
    }
    return respond({headers,rows,total:rows.length});
  }

  if (path.endsWith('/admin/workgroups')) return respond(demoWorkgroups);
  if (path.endsWith('/admin/employees')) return respond(employees);
  if (path.endsWith('/admin/audit')) return respond({items:[],total:0});
  if (path.endsWith('/admin/documents/retention')) return respond({defaultDays:null,tables:[]});
  if (path.endsWith('/tables/archive')) {
    if(!isDemoAdmin||hiddenAtStart.includes('archive'))return forbidden();
    return respond([...archivedTables.values()].map(({table,date})=>({
      id:table.id,name:table.name,description:table.description,archivedAt:date,columnCount:table.columns.length
    })));
  }
  if (path.endsWith('/tables')) return respond(hideTableDemo?[]:tables);
  if (path.endsWith('/view-settings')) return respond(viewSettings);
  if (path.includes(`/tables/${tableId}/record/`)) {
    const key=Number(path.split('/').at(-1));
    return respond({items:rows.filter(row=>row['id']===key),total:1,page:1,pageSize:25});
  }
  if (path.endsWith(`/tables/${tableId}/rows`)) {
    const search=request.params.get('search')?.toLocaleLowerCase('pl')||'';
    const selected=rows.filter(row=>Object.values(row).some(value=>String(value).toLocaleLowerCase('pl').includes(search)));
    const sort=request.params.get('sort');
    if (sort) {
      const direction=request.params.get('descending')==='true'?-1:1;
      selected.sort((a,b)=>String(a[sort]??'').localeCompare(String(b[sort]??''),'pl',{numeric:true})*direction);
    }
    const page=Number(request.params.get('page'))||1;
    const pageSize=Number(request.params.get('pageSize'))||25;
    return respond({items:selected.slice((page-1)*pageSize,page*pageSize),total:selected.length,page,pageSize});
  }
  if (path.endsWith('/activity')) return respond({events:[],attachments:[]});
  return respond([]);
};

export function sendTutorialAction(action: string) {
  if (isTutorialPreview) window.parent.postMessage({
    type:'zl-tutorial-action', action, revision:previewParams.get('revision')
  },window.location.origin);
}
