import { HttpErrorResponse, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import type { Column, Employee, ManagedTable, TableViewSettings } from './models';

export const tutorialPreviewPath = '/tutorial-preview';
const previewParams = new URLSearchParams(window.location.search);
export const isTutorialPreview = window.location.pathname === tutorialPreviewPath && window.parent !== window;
export const tutorialPreviewView = isTutorialPreview ? previewParams.get('view') : null;
const isDemoAdmin = previewParams.get('role') === 'admin';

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
const viewSettings: TableViewSettings = {
  activeColumnName:null, activeOnlyByDefault:false, visibleColumns:columns.map(column=>column.name), historyRelations:[]
};

function sessionDeadlines() {
  const now=Date.now();
  return {serverNow:new Date(now).toISOString(), idleExpiresAt:new Date(now+600_000).toISOString(),
    expiresAt:new Date(now+3_600_000).toISOString(), otpEnabled:false, requireOtp:false};
}

// The preview never forwards HttpClient requests, including routes without sample data.
export const tutorialPreviewApi: HttpInterceptorFn = request => {
  const path=new URL(request.url,window.location.origin).pathname;
  const respond=(body:unknown)=>of(new HttpResponse({body:structuredClone(body)}));
  if (request.method==='POST'&&path.endsWith('/auth/activity')) return respond(sessionDeadlines());
  if (request.method!=='GET') {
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
  if (path.endsWith('/admin/employees')) return respond(employees);
  if (path.endsWith('/admin/audit')) return respond({items:[],total:0});
  if (path.endsWith('/admin/documents/retention')) return respond({defaultDays:null,tables:[]});
  if (path.endsWith('/tables')) return respond(tables);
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
