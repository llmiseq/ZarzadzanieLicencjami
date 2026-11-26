import { CommonModule } from '@angular/common';
import { Component, EventEmitter, Input, OnChanges, OnDestroy, Output, SimpleChanges, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { environment } from '../environments/environment';

import { WORKSPACE_MODULES } from './workspace-modules';

type TicketStatus='open'|'in_progress'|'closed'|'rejected'|'archived';
interface Topic { name:string; enabled:boolean; }
interface SupportSettings {
 hiddenModules:string[];
 enabled:boolean;
 maxAccounts:number|null;
 archiveRetentionDays:number;
 passwordResetRequestsEnabled:boolean;
 employeeArchiveEnabled:boolean;
 topics:Topic[];
}
interface Ticket { id:string; workgroup?:string|null; subject:string; topic:string|null; status:TicketStatus; stateReason:string|null; isFlagged:boolean; createdAt:string; updatedAt:string; createdByAccountId:string; createdBy:string; lastMessageAt:string; }
interface Message { id:string; body:string; createdAt:string; authorAccountId:string; author:string; isAdmin:boolean; }
interface TicketDetail extends Ticket { messages:Message[]; }

@Component({selector:'zl-support',standalone:true,imports:[CommonModule,FormsModule],template:`
<section class="support-board">
 <header class="support-heading"><div><span class="eyebrow">{{mode==='settings'?'USTAWIENIA MODUŁU':'KONTAKT Z ADMINISTRATOREM'}}</span><h2>{{mode==='settings'?'Moduły i komunikacja':initialStatus==='archived'?'Archiwum rozmów':'Wiadomości'}}</h2><p>{{mode==='settings'?'Wybierz moduły dostępne w przestrzeni roboczej.':'Rozmowy są rejestrowane i przechowywane w aplikacji zgodnie z ustawioną retencją.'}}</p></div></header>
 <fieldset *ngIf="mode==='settings'&&isAdmin" class="support-settings-fields" [disabled]="!settingsLoaded">
  <ng-template #moduleInfo let-key="key" let-label="label" let-description="description">
   <span class="module-info">
    <button #info type="button" class="module-info-button" [attr.aria-label]="'Informacje: '+label"
      [attr.aria-describedby]="'module-info-'+key" (click)="info.focus()">i</button>
    <span class="module-tooltip" role="tooltip" [id]="'module-info-'+key">{{description}}</span>
   </span>
  </ng-template>
  <div class="module-list">
   <section *ngFor="let module of workspaceModules" class="module-row">
    <div class="module-row-head">
     <div class="module-row-title">
      <strong>{{module.label}}</strong>
      <ng-container *ngTemplateOutlet="moduleInfo; context: module"></ng-container>
     </div>
     <label class="switch-option">
      <input type="checkbox" [checked]="!hiddenModules.includes(module.key)" (change)="toggleModule(module.key)" [attr.aria-label]="module.label">
      <span>{{hiddenModules.includes(module.key)?'Wyłączony':'Włączony'}}</span>
     </label>
    </div>
    <details *ngIf="!hiddenModules.includes(module.key)&&module.settings" class="module-details">
     <summary>Konfiguracja</summary>
     <button type="button" class="btn btn-sm btn-outline-primary" (click)="openModuleSettings.emit(module.key)">Otwórz ustawienia</button>
    </details>
   </section>
   <section class="module-row">
    <div class="module-row-head">
     <div class="module-row-title"><strong>Kontakt z administratorem</strong>
      <ng-container *ngTemplateOutlet="moduleInfo; context: {key:'contact', label:'Kontakt z administratorem', description:'Pozwala użytkownikom wysyłać zgłoszenia i czytać odpowiedzi administratora.'}"></ng-container>
     </div><label class="switch-option"><input type="checkbox" [(ngModel)]="enabled" (ngModelChange)="saveSettings()" aria-label="Kontakt z administratorem"><span>{{enabled?'Włączony':'Wyłączony'}}</span></label></div>
    <details *ngIf="enabled" class="module-details"><summary>Konfiguracja kontaktu</summary>
  <section class="support-config-card"><h3>Archiwum rozmów</h3><p>Zarchiwizowane rozmowy i ich wiadomości są automatycznie usuwane po upływie wybranego okresu.</p><label>Przechowuj przez (dni)<input class="form-control" type="number" min="1" max="3650" [(ngModel)]="archiveRetentionDays" (blur)="saveSettings()"></label></section>
  <section class="support-config-card"><header><div><h3>Tematy rozmów</h3><p>Wybierz tematy widoczne przy tworzeniu wiadomości.</p></div><button type="button" class="btn btn-outline-primary" (click)="addTopic()">＋ Dodaj temat</button></header><article *ngFor="let topic of topics;let i=index" class="support-topic-row"><input class="form-control" [(ngModel)]="topic.name" (blur)="saveSettings()" [name]="'topic'+i" maxlength="80" aria-label="Nazwa tematu"><label><input type="checkbox" [(ngModel)]="topic.enabled" [name]="'topicEnabled'+i" (change)="saveSettings()"> Aktywny</label><button type="button" class="btn btn-sm btn-outline-danger" (click)="removeTopic(i)" aria-label="Usuń temat" data-action-control="delete"><span class="action-control-label">Usuń</span><span class="action-control-icon" aria-hidden="true">🗑︎</span></button></article><p *ngIf="!topics.length" class="empty-small">Dodaj co najmniej jeden temat, aby użytkownicy mogli rozpocząć rozmowę.</p></section></details></section>
   <section class="module-row">
    <div class="module-row-head">
     <div class="module-row-title"><strong>Prośby o reset hasła</strong>
      <ng-container *ngTemplateOutlet="moduleInfo; context: {key:'password-reset', label:'Prośby o reset hasła', description:'Pozwala poprosić administratora o nowe hasło tymczasowe z ekranu logowania.'}"></ng-container>
     </div><label class="switch-option"><input type="checkbox" [(ngModel)]="passwordResetRequestsEnabled" (ngModelChange)="saveSettings()" aria-label="Prośby o reset hasła"><span>{{passwordResetRequestsEnabled?'Włączone':'Wyłączone'}}</span></label></div>
   </section>
   <section class="module-row">
    <div class="module-row-head">
     <div class="module-row-title"><strong>Archiwum użytkowników</strong>
      <ng-container *ngTemplateOutlet="moduleInfo; context: {key:'employee-archive', label:'Archiwum użytkowników', description:'Pozwala zablokować konto przez archiwizację i przywrócić je później z zachowanymi uprawnieniami.'}"></ng-container>
     </div><label class="switch-option"><input type="checkbox" [(ngModel)]="employeeArchiveEnabled" (ngModelChange)="saveSettings()" aria-label="Archiwum użytkowników"><span>{{employeeArchiveEnabled?'Włączone':'Wyłączone'}}</span></label></div>
   </section>
   <section class="module-row">
    <div class="module-row-title"><strong>Limit kont użytkowników</strong>
     <ng-container *ngTemplateOutlet="moduleInfo; context: {key:'account-limit', label:'Limit kont użytkowników', description:'Ogranicza liczbę aktywnych kont użytkowników. Puste pole oznacza brak limitu.'}"></ng-container>
    </div>
    <details class="module-details"><summary>Konfiguracja limitu</summary><label class="module-limit">Maksymalna liczba kont<input class="form-control" type="number" min="1" max="100000" [(ngModel)]="maxAccounts" (blur)="saveSettings()" placeholder="Bez limitu"></label></details>
   </section>
  </div>
 </fieldset>
 <ng-container *ngIf="mode==='tickets'">
  <p *ngIf="!enabled&&!isAdmin" class="hint-box">Kontakt z administratorem jest obecnie wyłączony. W razie utraty hasła użyj kodu odzyskiwania albo wyślij administratorowi prośbę o reset hasła.</p>
  <p *ngIf="!enabled&&isAdmin" class="hint-box">Moduł jest wyłączony. Dotychczasowe rozmowy wrócą do panelu po ponownym włączeniu modułu.</p>
  <div *ngIf="enabled" class="support-layout">
   <aside class="support-ticket-list">
    <div class="support-list-toolbar"><label *ngIf="initialStatus!=='archived'">Status<select class="form-select" [(ngModel)]="statusFilter" (ngModelChange)="loadTickets()"><option value="all">Poza archiwum</option><option value="open">Nowe</option><option value="in_progress">W trakcie</option><option value="closed">Zrobione</option><option value="rejected">Odrzucone</option><option value="archived">Archiwum</option></select></label><label>Sortuj<select class="form-select" [(ngModel)]="sortMode" (ngModelChange)="loadTickets()"><option value="updated">Ostatnia aktywność</option><option value="created">Najnowsze utworzone</option></select></label><label *ngIf="isAdmin">Temat<select class="form-select" [(ngModel)]="topicFilter" (ngModelChange)="loadTickets()"><option value="all">Wszystkie tematy</option><option *ngFor="let topic of activeTopics" [value]="topic.name">{{topic.name}}</option></select></label></div>
    <label *ngIf="isAdmin&&workgroups.length">Grupa pracownicza
      <select class="form-select" [(ngModel)]="groupFilter" (ngModelChange)="changeGroupFilter()">
        <option value="">Wszystkie grupy</option>
        <option *ngFor="let group of workgroups" [value]="group.id">{{group.name}}</option>
      </select>
    </label>
    <p *ngIf="loading" class="empty-small">Wczytuję zgłoszenia…</p>
    <button *ngFor="let ticket of tickets" type="button" class="support-ticket-card" [class.selected]="selectedId===ticket.id" (click)="openTicket(ticket)"><span class="support-ticket-top"><strong>{{ticket.subject}}</strong><span *ngIf="ticket.isFlagged" class="support-flag" aria-label="Oflagowane">⚑</span></span><span>{{ticket.topic||'Bez tematu'}} · {{isAdmin?ticket.createdBy:statusLabel(ticket.status)}}<ng-container *ngIf="isAdmin&&ticket.workgroup"> · {{ticket.workgroup}}</ng-container></span><small>{{statusLabel(ticket.status)}} · {{ticket.updatedAt|date:'dd.MM.yyyy HH:mm'}}</small></button>
    <p *ngIf="!loading&&!tickets.length" class="empty-small">Nie ma jeszcze zgłoszeń dla wybranego statusu.</p>
    <button *ngIf="!isAdmin" type="button" class="btn btn-primary support-new-button" (click)="startNewTicket()">＋ Nowe zgłoszenie</button>
   </aside>
   <section class="support-conversation">
    <form *ngIf="creating" class="support-compose" (ngSubmit)="createTicket()"><h3>Nowa wiadomość</h3><label>Temat<select class="form-select" [(ngModel)]="newTopic" name="topic" required><option value="" disabled>Wybierz temat</option><option *ngFor="let topic of activeTopics" [value]="topic.name">{{topic.name}}</option></select></label><label>Tytuł<input class="form-control" [(ngModel)]="newSubject" name="subject" maxlength="160" required></label><label>Wiadomość<textarea class="form-control" [(ngModel)]="draftMessage" name="firstMessage" maxlength="10000" rows="6" required></textarea></label><p *ngIf="error" class="alert alert-danger" role="alert">{{error}}</p><div><button type="button" class="btn btn-outline-secondary" (click)="creating=false">Anuluj</button><button type="submit" class="btn btn-primary" [disabled]="busy||!newTopic||!newSubject.trim()||!draftMessage.trim()">{{busy?'Wysyłanie…':'Wyślij wiadomość'}}</button></div></form>
    <ng-container *ngIf="selected as ticket">
      <header class="support-thread-header"><div><span class="eyebrow">{{ticket.topic||'Rozmowa'}} · {{ticket.id|slice:0:8}}</span><h3>{{ticket.subject}}</h3><small>{{isAdmin?ticket.createdBy:'Rozmowa'}} · {{ticket.createdAt|date:'dd.MM.yyyy HH:mm'}}</small><span class="support-status-pill" [attr.data-status]="ticket.status">{{statusLabel(ticket.status)}}</span></div><div *ngIf="isAdmin" class="support-ticket-controls"><button *ngIf="ticket.status==='open'||ticket.status==='closed'||ticket.status==='rejected'" type="button" class="btn btn-sm btn-outline-primary" (click)="beginStatusChange('in_progress')">W trakcie</button><button *ngIf="ticket.status!=='closed'&&ticket.status!=='rejected'&&ticket.status!=='archived'" type="button" class="btn btn-sm btn-outline-success" (click)="beginStatusChange('closed')" data-action-control="approve"><span class="action-control-label">Oznacz jako zrobione</span><span class="action-control-icon" aria-hidden="true">✓</span></button><button *ngIf="ticket.status==='open'||ticket.status==='in_progress'" type="button" class="btn btn-sm btn-outline-danger" (click)="beginStatusChange('rejected')" data-action-control="reject"><span class="action-control-label">Odrzuć</span><span class="action-control-icon" aria-hidden="true">×</span></button><button *ngIf="ticket.status!=='archived'" type="button" class="btn btn-sm employee-archive-button" (click)="beginStatusChange('archived')" data-action-control="archive"><span class="action-control-label">Archiwizuj</span><span class="action-control-icon" aria-hidden="true">▣</span></button><button *ngIf="ticket.status==='archived'" type="button" class="btn btn-sm btn-outline-primary" (click)="beginStatusChange('open')" data-action-control="restore"><span class="action-control-label">Przywróć</span><span class="action-control-icon" aria-hidden="true">↶</span></button><button type="button" class="btn btn-sm" [class.btn-warning]="ticket.isFlagged" [class.btn-outline-secondary]="!ticket.isFlagged" (click)="updateTicket({status:ticket.status,isFlagged:!ticket.isFlagged})">{{ticket.isFlagged?'⚑ Oflagowane':'⚐ Oflaguj'}}</button></div></header>

     <p *ngIf="ticket.stateReason" class="support-state-note">Powód ostatniej zmiany statusu: {{ticket.stateReason}}</p>
     <div class="support-messages"><article *ngFor="let item of ticket.messages" class="support-message" [class.from-admin]="item.isAdmin"><header><strong>{{item.isAdmin?'Administrator':item.author}}</strong><time>{{item.createdAt|date:'dd.MM.yyyy HH:mm'}}</time></header><p>{{item.body}}</p></article></div>
     <form *ngIf="ticket.status!=='closed'&&ticket.status!=='rejected'&&ticket.status!=='archived'&&enabled" class="support-reply" (ngSubmit)="reply()"><label>Odpowiedź<textarea class="form-control" [(ngModel)]="draftMessage" name="reply" maxlength="10000" rows="3" required placeholder="Napisz wiadomość…"></textarea></label><p *ngIf="error" class="alert alert-danger" role="alert">{{error}}</p><div><span>Wiadomość trafi do {{isAdmin?ticket.createdBy:'administratora'}}.</span><button type="submit" class="btn btn-primary" [disabled]="busy||!draftMessage.trim()">{{busy?'Wysyłanie…':'Wyślij odpowiedź'}}</button></div></form>
     <p *ngIf="ticket.status==='closed'||ticket.status==='rejected'||ticket.status==='archived'" class="hint-box">{{ticket.status==='closed'?'Rozmowa została oznaczona jako zrobiona.':ticket.status==='rejected'?'Zgłoszenie zostało odrzucone.':'Rozmowa została zarchiwizowana.'}}</p>
    </ng-container>
    <div *ngIf="!selected&&!creating" class="support-empty"><span aria-hidden="true">✉</span><h3>Wybierz zgłoszenie</h3><p>Otwórz wątek, aby przeczytać wiadomości i odpowiedzieć.</p></div>
   </section>
  </div>
 </ng-container>
 <div *ngIf="pendingStatus&&selected as ticket" class="support-decision-backdrop" (keydown.escape)="cancelStatusChange()" (click)="cancelStatusChange()"><section class="support-decision-dialog" role="dialog" aria-modal="true" aria-labelledby="support-decision-title" (click)="$event.stopPropagation()"><header><span class="eyebrow">OBSŁUGA ROZMOWY</span><h3 id="support-decision-title">{{pendingStatus==='rejected'?'Odrzuć zgłoszenie':pendingStatus==='closed'?'Oznacz jako zrobione':pendingStatus==='archived'?'Archiwizuj rozmowę':pendingStatus==='open'?'Przywróć rozmowę':'Przenieś do realizacji'}}</h3></header><form (ngSubmit)="saveStatusChange(ticket)"><label>Powód decyzji<textarea class="form-control" [(ngModel)]="stateReason" name="stateReason" maxlength="500" rows="4" required placeholder="Krótko opisz powód"></textarea></label><p *ngIf="error" class="alert alert-danger">{{error}}</p><footer><button type="button" class="btn btn-outline-secondary" (click)="cancelStatusChange()">Anuluj</button><button type="submit" class="btn" [class.btn-danger]="pendingStatus==='rejected'" [class.btn-success]="pendingStatus!=='rejected'" [disabled]="busy||!stateReason.trim()">
  <span class="action-control-label">{{pendingStatus==='rejected'?'Odrzuć':'Potwierdź'}}</span>
  <span class="action-control-icon" aria-hidden="true">{{pendingStatus==='rejected'?'×':'✓'}}</span>
 </button></footer></form></section></div>
 <p *ngIf="error&&mode==='settings'" class="alert alert-danger" role="alert">{{error}}</p>
</section>`,styles:[`
.support-settings-fields{display:grid;gap:16px;min-width:0}.support-board{display:grid;gap:16px;width:100%;padding:clamp(18px,3vw,30px);border:1px solid var(--line);border-radius:10px;background:var(--surface);color:var(--ink)}
.support-heading,.support-settings-card,.support-ticket-list,.support-conversation{min-width:0}.support-heading{display:flex;align-items:center;justify-content:space-between;gap:12px}.support-heading h2{margin:4px 0;font-size:22px}.support-heading p{margin:0;color:var(--muted)}
.support-layout{display:grid;grid-template-columns:minmax(260px,340px) minmax(0,1fr);min-height:560px;border:1px solid var(--line);border-radius:10px;overflow:hidden}.support-ticket-list{display:grid;align-content:start;gap:8px;padding:12px;border-right:1px solid var(--line);background:var(--surface-muted)}.support-list-toolbar{display:grid;grid-template-columns:1fr 1fr;gap:8px}.support-list-toolbar label,.support-ticket-controls label{display:grid;gap:5px;color:var(--muted);font-size:12px}.support-ticket-card{display:grid;gap:4px;width:100%;padding:12px;border:1px solid var(--line);border-radius:8px;background:var(--surface);color:var(--ink);text-align:left}.support-ticket-card.selected{border-color:var(--accent);box-shadow:0 0 0 2px color-mix(in srgb,var(--accent) 15%,transparent)}.support-ticket-card>span:not(.support-ticket-top),.support-ticket-card small{color:var(--muted)}.support-ticket-top{display:flex;justify-content:space-between;gap:10px}.support-flag{color:#e3a048;font-size:18px}.support-new-button{margin-top:8px}
.support-conversation{display:grid;grid-template-rows:auto 1fr auto;min-height:0;padding:18px}.support-thread-header{display:flex;justify-content:space-between;gap:14px;padding-bottom:14px;border-bottom:1px solid var(--line)}.support-thread-header h3{margin:4px 0;font-size:19px;overflow-wrap:anywhere}.support-thread-header small{color:var(--muted)}.support-ticket-controls{display:flex;align-items:center;justify-content:flex-end;flex-wrap:wrap;gap:8px}.support-messages{display:grid;align-content:start;gap:10px;padding:14px 0;overflow:auto}.support-message{padding:12px;border:1px solid var(--line);border-radius:9px;background:var(--surface-muted)}.support-message.from-admin{border-left:4px solid var(--accent);background:color-mix(in srgb,var(--accent) 7%,var(--surface))}.support-message header{display:flex;justify-content:space-between;gap:8px}.support-message time{color:var(--muted);font-size:12px}.support-message p{margin:8px 0 0;white-space:pre-wrap;overflow-wrap:anywhere}.support-reply,.support-compose,.support-state-reason{display:grid;gap:10px;padding-top:12px;border-top:1px solid var(--line)}.support-reply label,.support-compose label,.support-state-reason label{display:grid;gap:6px}.support-reply>div,.support-compose>div,.support-state-reason>div{display:flex;justify-content:space-between;align-items:center;gap:8px}.support-reply>div span{color:var(--muted);font-size:12px}.support-compose{align-content:start;max-width:720px}.support-status-pill{display:inline-flex;margin-top:8px;padding:4px 10px;border-radius:999px;background:var(--surface-muted);color:var(--muted);font-size:12px;font-weight:700}.support-status-pill[data-status="rejected"]{background:var(--bs-danger-bg-subtle);color:var(--bs-danger-text-emphasis)}.support-status-pill[data-status="closed"]{background:#e8f5ed;color:#167348}.support-status-pill[data-status="archived"]{background:#fff4e5;color:#a85c00}.support-decision-backdrop{position:fixed;inset:0;z-index:1200;display:grid;place-items:center;padding:20px;background:#17212dcc}.support-decision-dialog{width:min(560px,100%);padding:24px;border:1px solid var(--line);border-top:4px solid var(--accent);border-radius:12px;background:var(--surface);box-shadow:0 22px 70px #0004}.support-decision-dialog h3{margin:5px 0 18px}.support-decision-dialog form,.support-decision-dialog label{display:grid;gap:12px}.support-decision-dialog footer{display:flex;justify-content:flex-end;gap:8px}.support-state-note{padding:8px 10px;border-left:3px solid var(--line);background:var(--surface-muted);color:var(--muted)}.support-settings-card{display:grid;grid-template-columns:auto 1fr auto auto;align-items:center;gap:14px;padding:18px;border:1px solid var(--line);border-radius:10px;background:var(--surface-muted)}.support-settings-card h3,.support-settings-card p{margin:0}.support-settings-card p{margin-top:4px;color:var(--muted)}.support-settings-icon{display:grid;width:44px;height:44px;place-items:center;border-radius:12px;background:var(--surface);color:var(--accent);font-size:24px}.support-toggle{display:flex;align-items:center;gap:8px;white-space:nowrap}.support-empty{display:grid;align-content:center;justify-items:center;text-align:center;color:var(--muted)}.support-empty>span{font-size:36px;color:var(--accent)}.support-empty h3{margin:8px 0 4px;color:var(--ink)}.support-empty p{margin:0}
@media(max-width:800px){.support-layout{grid-template-columns:1fr;min-height:0}.support-ticket-list{border-right:0;border-bottom:1px solid var(--line);max-height:360px;overflow:auto}.support-settings-card{grid-template-columns:auto 1fr}.support-toggle,.support-settings-card>button,.support-settings-card>span{grid-column:2}.support-thread-header{flex-direction:column}.support-ticket-controls{justify-content:flex-start;flex-wrap:wrap}}
` ]})
export class SupportComponent implements OnChanges, OnDestroy {
 @Input() mode:'tickets'|'settings'='tickets'; @Input() isAdmin=false; @Input() initialStatus:'all'|'archived'='all'; @Output() openModuleSettings=new EventEmitter<string>(); @Output() settingsSaved=new EventEmitter<void>(); @Output() unreadCountChange=new EventEmitter<number>();
 private http=inject(HttpClient); private url=environment.apiUrl+'/support';
 readonly workspaceModules=WORKSPACE_MODULES;
 workgroups:{id:string;name:string}[]=[];
 groupFilter='';
 hiddenModules:string[]=[];
 enabled=true; settingsLoaded=false; maxAccounts:number|null=null; archiveRetentionDays=180; passwordResetRequestsEnabled=true; employeeArchiveEnabled=true; topics:Topic[]=[]; busy=false; loading=false; error=''; tickets:Ticket[]=[]; selected:TicketDetail|null=null; selectedId=''; creating=false; newSubject=''; newTopic=''; draftMessage=''; statusFilter='all'; topicFilter='all'; sortMode='updated'; pendingStatus:TicketStatus|null=null; stateReason=''; private refreshTimer:number|null=null; private pendingSettings:SupportSettings|null=null; private configSaving=false;
 get activeTopics(){return this.topics.filter(topic=>topic.enabled);}
 ngOnChanges(changes:SimpleChanges){if(changes['mode']||changes['isAdmin']||changes['initialStatus']){if(this.refreshTimer!==null)window.clearInterval(this.refreshTimer);if(this.mode==='settings'&&this.isAdmin)this.loadSettings();else{this.statusFilter=this.initialStatus;this.loadStatus();this.loadWorkgroups();this.refreshUnreadCount();this.refreshTimer=window.setInterval(()=>{this.loadTickets();this.refreshUnreadCount();},15000);}}}
 ngOnDestroy(){if(this.refreshTimer!==null)window.clearInterval(this.refreshTimer);}
 loadStatus(){this.http.get<{enabled:boolean;topics:Topic[]}>(this.url+'/status').subscribe({next:value=>{this.enabled=value.enabled;this.topics=value.topics; if(this.enabled||this.isAdmin)this.loadTickets();},error:error=>this.fail(error)});}
 private loadWorkgroups(){
  if(!this.isAdmin)return;
  this.http.get<{id:string;name:string}[]>(environment.apiUrl+'/admin/workgroups')
   .subscribe({next:groups=>this.workgroups=groups,error:()=>{this.workgroups=[];}});
 }
 private refreshUnreadCount(){if(!this.isAdmin)return;this.http.get<{count:number}>(this.url+'/unread-count').subscribe({next:value=>this.unreadCountChange.emit(value.count),error:()=>{}});}
 loadSettings(){
  this.settingsLoaded=false;
  this.http.get<SupportSettings>(this.url+'/settings').subscribe({
   next:value=>{Object.assign(this,value);this.settingsLoaded=true;},
   error:error=>this.fail(error)
  });
 }

 toggleModule(key:string){
  this.hiddenModules=this.hiddenModules.includes(key)?this.hiddenModules.filter(item=>item!==key):[...this.hiddenModules,key];
  this.saveSettings();
 }

 saveSettings(){
  if(!this.settingsLoaded)return;
  this.pendingSettings={
   enabled:this.enabled,
   hiddenModules:this.hiddenModules,
   maxAccounts:this.maxAccounts,
   archiveRetentionDays:Number(this.archiveRetentionDays),
   passwordResetRequestsEnabled:this.passwordResetRequestsEnabled,
   employeeArchiveEnabled:this.employeeArchiveEnabled,
   topics:this.topics.map(topic=>({...topic}))
  };
  this.persistSettings();
 }

 // Keep saves in order when the administrator changes several settings quickly.
 // W trakcie zapisu przechowujemy najnowszą pełną konfigurację. Starsza odpowiedź
 // nie nadpisuje pól, które administrator zmienił w międzyczasie.
 private persistSettings(){
  if(this.configSaving||!this.pendingSettings)return;
  const settings=this.pendingSettings;
  this.pendingSettings=null;
  this.configSaving=true;
  this.error='';
   this.http.put(this.url+'/settings',settings).subscribe({
   next:()=>{
    this.configSaving=false;
    this.settingsSaved.emit();
    this.persistSettings();
   },
   error:error=>{
    this.configSaving=false;
    this.fail(error);
    this.persistSettings();
   }
  });
 }
 addTopic(){if(this.topics.length>=30){this.error='Można dodać maksymalnie 30 tematów.';return;}this.topics=[...this.topics,{name:'Nowy temat',enabled:true}];this.saveSettings();}
 removeTopic(index:number){this.topics=this.topics.filter((_,i)=>i!==index);this.saveSettings();}
 changeGroupFilter(){
  this.selectedId='';
  this.selected=null;
  this.tickets=[];
  this.loadTickets();
 }

 loadTickets(){
  if(this.mode!=='tickets'||!this.enabled||this.loading)return;
  this.loading=true;
  this.error='';
  const group=this.groupFilter;
  const params={status:this.statusFilter,sort:this.sortMode,topic:this.topicFilter,...(group?{groupId:group}:{})};
  this.http.get<Ticket[]>(this.url+'/tickets',{params}).subscribe({
   next:items=>{
    this.loading=false;
    if(group!==this.groupFilter){this.loadTickets();return;}
    this.tickets=items;
    if(this.selectedId&&items.some(item=>item.id===this.selectedId))this.refreshTicketDetail();
    else this.selected=null;
   },
   error:error=>{
    this.loading=false;
    if(group!==this.groupFilter)this.loadTickets();
    else this.fail(error);
   }
  });
 }
 private refreshTicketDetail(){
  const id=this.selectedId;
  // Szczegóły uzupełniają pozycję listy, która zawiera też nazwę zgłaszającego.
  const summary=this.tickets.find(item=>item.id===id);
  if(!summary)return;
  this.http.get<TicketDetail>(`${this.url}/tickets/${id}`).subscribe({
   next:value=>{if(this.selectedId===id)this.selected={...summary,...value};},
   error:error=>{if(this.selectedId===id)this.fail(error);}
  });
 }
 openTicket(ticket:Ticket){this.creating=false;this.selectedId=ticket.id;this.http.get<TicketDetail>(`${this.url}/tickets/${ticket.id}`).subscribe({next:value=>{if(this.selectedId===ticket.id)this.selected={...ticket,...value};},error:error=>this.fail(error)});}
 startNewTicket(){this.selected=null;this.selectedId='';this.creating=true;this.newSubject='';this.newTopic=this.activeTopics[0]?.name||'';this.draftMessage='';this.error='';}
 createTicket(){if(this.busy||!this.newTopic||!this.newSubject.trim()||!this.draftMessage.trim())return;this.busy=true;this.error='';this.http.post<{id:string}>(this.url+'/tickets',{subject:this.newSubject,message:this.draftMessage,topic:this.newTopic}).subscribe({next:value=>{this.busy=false;this.creating=false;this.draftMessage='';this.selectedId=value.id;this.loadTickets();},error:error=>{this.busy=false;this.fail(error);}});}
 reply(){if(!this.selected||this.busy||!this.draftMessage.trim())return;this.busy=true;this.error='';this.http.post(`${this.url}/tickets/${this.selected.id}/messages`,{message:this.draftMessage}).subscribe({next:()=>{this.busy=false;this.draftMessage='';this.loadTickets();},error:error=>{this.busy=false;this.fail(error);}});}
 beginStatusChange(status:TicketStatus){if(!this.selected||status===this.selected.status)return;this.pendingStatus=status;this.stateReason='';this.error='';}
 cancelStatusChange(){this.pendingStatus=null;this.stateReason='';this.error='';}
 saveStatusChange(ticket:TicketDetail){if(this.busy||!this.pendingStatus||!this.stateReason.trim())return;const status=this.pendingStatus;this.busy=true;this.http.patch(`${this.url}/tickets/${ticket.id}`,{status,isFlagged:ticket.isFlagged,reason:this.stateReason.trim()}).subscribe({next:()=>{this.busy=false;this.pendingStatus=null;this.stateReason='';this.error='';this.loadTickets();},error:error=>{this.busy=false;this.fail(error);}});}
 updateTicket(value:{status:TicketStatus;isFlagged:boolean}){if(!this.selected)return;this.http.patch(`${this.url}/tickets/${this.selected.id}`,value).subscribe({next:()=>{if(this.selected)this.selected={...this.selected,...value,updatedAt:new Date().toISOString()};this.loadTickets();},error:error=>this.fail(error)});}
 statusLabel(status:TicketStatus){return status==='open'?'Nowe':status==='in_progress'?'W trakcie':status==='closed'?'Zrobione':status==='rejected'?'Odrzucone':'Archiwum';}
 private fail(error:any){this.error=error?.error?.message||'Nie udało się wykonać tej operacji.';}
}
