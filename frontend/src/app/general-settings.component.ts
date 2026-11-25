import { Component, Input, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { environment } from '../environments/environment';

interface GeneralSettings {
  locationName:string;
  timeZoneId:string;
  reportRetentionDays:number|null;
  auditRetentionDays:number|null;
  dataBufferDays:number;
  modificationBufferDays:number;
  choices:{locationName:string;timeZoneId:string}[];
}
interface TableRetention {tableId:string;name:string;hasOverride:boolean;retentionDays:number|null;mode:'default'|'days'|'forever';days:number;}

@Component({
  selector:'zl-general-settings',standalone:true,imports:[CommonModule,FormsModule],
  template:`
    <section class="general-settings-card">
      <div class="settings-panel" *ngIf="activePanel==='general'">
      <div class="settings-heading"><span class="settings-icon">◷</span><div><h2>Strefa czasowa raportów</h2><p>To ustawienie określa lokalny czas używany w nagłówkach nowych raportów PDF.</p></div></div>
      <label for="report-location">Miejscowość wyświetlana w raporcie</label>
      <input id="report-location" class="form-control" maxlength="100" [(ngModel)]="locationName" placeholder="Wpisz miejscowość, np. Kraków" [disabled]="loading||saving">
      <label for="report-time-zone" class="timezone-label">Strefa czasowa</label>
      <select id="report-time-zone" class="form-select" [(ngModel)]="timeZoneId" [disabled]="loading||saving">
        <option *ngFor="let choice of choices" [ngValue]="choice.timeZoneId">{{choice.locationName}} · {{choice.timeZoneId}}</option>
      </select>
      <div class="timezone-preview" *ngIf="timeZoneId"><span>Strefa systemowa</span><strong>{{timeZoneId}}</strong><span>Aktualny czas</span><strong>{{currentTime}}</strong></div>
      <p class="settings-note">Data i godzina widoczne w raporcie mogą być ustawione osobno podczas jego tworzenia. Archiwum zachowuje rzeczywistą datę utworzenia.</p>
      </div><div class="settings-panel retention-panels" *ngIf="activePanel==='retention'"><details class="retention-accordion"><summary><strong>Dane tabel</strong><small>Okres przechowywania dokumentacji przypisanej do tabel</small><span aria-hidden="true">⌄</span></summary><div class="retention-accordion-content"><section class="retention-section"><div class="retention-heading"><div><h3>Retencja według tabel</h3><p>Ustawienie tabeli zastępuje wartość domyślną. Przy raporcie obejmującym kilka tabel obowiązuje najkrótszy termin.</p></div><button class="btn btn-primary btn-sm" (click)="saveTableRetention()" [disabled]="tableRetentionBusy||!tableRetentionDirty||!validTableRetention">{{tableRetentionBusy?'Zapisywanie…':'Zapisz retencję tabel'}}</button></div><p *ngIf="tableRetentionLoadFailed" class="settings-error" role="alert">{{tableRetentionMessage}}</p><div class="table-responsive"><table class="table table-retention"><thead><tr><th>Tabela</th><th>Przechowywanie</th><th>Liczba dni</th></tr></thead><tbody><tr *ngFor="let item of tableRetention"><td><strong>{{item.name}}</strong></td><td><select class="form-select" [(ngModel)]="item.mode" (ngModelChange)="tableRetentionDirty=true"><option value="default">Domyślna: {{reportForever?'bezterminowo':reportDays+' dni'}}</option><option value="days">Ustaw dla tabeli</option><option value="forever">Bezterminowo</option></select></td><td><input class="form-control days-input" type="number" min="1" max="36500" [(ngModel)]="item.days" [disabled]="item.mode!=='days'" (ngModelChange)="tableRetentionDirty=true" aria-label="Liczba dni retencji"></td></tr><tr *ngIf="!tableRetention.length&&!tableRetentionLoadFailed"><td colspan="3">{{tableRetentionLoading?'Wczytywanie tabel…':'Nie ma jeszcze tabel.'}}</td></tr></tbody></table></div><p class="settings-message" aria-live="polite">{{tableRetentionMessage}}</p></section></div></details>
      <details class="retention-accordion"><summary><strong>Dane dokumentów</strong><small>Retencja raportów PDF zapisanych w archiwum</small><span aria-hidden="true">⌄</span></summary><div class="retention-accordion-content"><section class="retention-section"><h3>Retencja archiwum dokumentów</h3><p>Raport jest usuwany automatycznie po upływie ustawionego czasu. Tabela może mieć własną regułę w zakładce Archiwum.</p><label class="retention-input">Przechowuj domyślnie przez <span><input class="form-control" type="number" min="1" max="36500" [(ngModel)]="reportDays" [disabled]="reportForever||loading||saving"> dni</span></label><label class="forever-option"><input type="checkbox" [(ngModel)]="reportForever" [disabled]="loading||saving"> Przechowuj bezterminowo</label></section></div></details>
      <details class="retention-accordion"><summary><strong>Dziennik zdarzeń</strong><small>Okres przechowywania wpisów audytowych</small><span aria-hidden="true">⌄</span></summary><div class="retention-accordion-content"><section class="retention-section"><h3>Retencja dziennika bezpieczeństwa</h3><p>Wybierz, jak długo przechowywać zdarzenia. Eksport i przegląd dziennika są dostępne wyłącznie dla administratora.</p><label class="retention-input">Przechowuj wpisy przez <span><input class="form-control" type="number" min="1" max="36500" [(ngModel)]="auditDays" [disabled]="auditForever||loading||saving"> dni</span></label><label class="forever-option"><input type="checkbox" [(ngModel)]="auditForever" [disabled]="loading||saving"> Przechowuj bezterminowo</label></section></div></details></div><div id="change-buffer-settings" class="settings-panel" *ngIf="activePanel==='buffer'"><section class="retention-section"><h3>Bufor usunięć i modyfikacji</h3><p>Przechowuj kopię poprzedniej wersji rekordu przez wskazany czas. Administrator może przywrócić usunięty rekord albo cofnąć modyfikację. Załączniki pozostają powiązane z rekordem i wrócą razem z nim.</p><div class="buffer-grid"><label class="retention-input">Bufor usunięć / odzyskiwania <span><input class="form-control" type="number" min="1" max="30" [(ngModel)]="dataBufferDays" [disabled]="loading||saving"> dni</span></label><label class="retention-input">Bufor modyfikacji <span><input class="form-control" type="number" min="1" max="365" [(ngModel)]="modificationBufferDays" [disabled]="loading||saving"> dni</span></label></div><small class="text-secondary">Domyślnie 3 dni dla obu buforów. Zakres: 1–30 dni dla usunięć i 1–365 dni dla modyfikacji.</small></section>
      </div><p class="settings-message" aria-live="polite">{{message}}</p>
      <button class="btn btn-primary" (click)="save()" [disabled]="loading||saving||!dirty||!validDays">{{saving?'Zapisywanie…':'Zapisz ustawienia'}}</button>
    </section>`,
  styles:[`.retention-panels{display:grid;gap:12px}.retention-accordion{border:1px solid var(--line);border-radius:8px;background:var(--surface);overflow:hidden}.retention-accordion>summary{display:grid;grid-template-columns:1fr auto;align-items:center;gap:3px 14px;padding:15px 18px;cursor:pointer;list-style:none;background:var(--surface-muted,var(--bs-tertiary-bg))}.retention-accordion>summary::-webkit-details-marker{display:none}.retention-accordion>summary strong{font-size:15px;color:var(--ink)}.retention-accordion>summary small{grid-row:2;color:var(--muted);font-size:12px}.retention-accordion>summary span{grid-column:2;grid-row:1/3;color:var(--muted);transition:transform .15s ease}.retention-accordion[open]>summary span{transform:rotate(180deg)}.retention-accordion-content{padding:0 18px 16px}.retention-accordion-content .retention-section{border-top:0;margin-top:0;padding-top:16px}.general-settings-card{max-width:100%;background:var(--surface);border:1px solid var(--line);border-radius:8px;padding:clamp(18px,3vw,30px);margin:16px 0}.settings-panel{padding:4px 0 12px}.settings-heading{display:flex;align-items:center;gap:14px;margin-bottom:24px}.settings-icon{width:42px;height:42px;display:grid;place-items:center;border-radius:9px;background:#edf2f7;color:#244f70;font-size:23px}.settings-heading h2{font-size:19px;margin:0 0 5px}.settings-heading p,.settings-note,.retention-section p{color:var(--muted);margin:0}.general-settings-card>label{display:block;font-weight:600;margin-bottom:7px}.timezone-preview{display:grid;grid-template-columns:1fr 1fr;gap:8px 18px;padding:15px;margin-top:16px;background:var(--surface-muted,var(--bs-tertiary-bg));border:1px solid var(--line);border-radius:7px}.timezone-preview span{color:var(--muted)}.settings-note{font-size:13px;margin:16px 0}.retention-section{border-top:1px solid var(--line);margin-top:20px;padding-top:18px}.retention-section h3{font-size:16px;margin:0 0 7px}.retention-section p{font-size:13px;margin-bottom:12px}.retention-heading{display:flex;align-items:center;justify-content:space-between;gap:14px;margin-bottom:12px}.buffer-grid{display:grid;grid-template-columns:1fr 1fr;gap:20px;margin:10px 0}.buffer-admin{max-height:440px;overflow:auto;margin-top:18px;padding:14px;background:var(--surface-muted);border:1px solid var(--line);border-radius:5px}.buffer-admin article{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:10px 0;border-top:1px solid var(--line)}.buffer-admin article div{display:grid;gap:4px}.buffer-admin article small{color:var(--muted)}.buffer-admin h4{font-size:15px;margin:0}.table-retention{color:var(--text);margin:0}.table-retention th{color:var(--muted);font-size:12px;text-transform:uppercase}.table-retention td{min-width:140px}.days-input{max-width:140px}.retention-input{display:flex;align-items:center;gap:8px;font-weight:600}.retention-input span{display:flex;align-items:center;gap:8px}.retention-input input{width:130px}.forever-option{display:flex!important;align-items:center;gap:8px;margin:10px 0 0!important;font-weight:400!important}.forever-option input{accent-color:#315f88}.settings-message{min-height:20px;color:var(--muted)}.settings-error{color:#b42318!important}@media(max-width:560px){.timezone-preview,.buffer-grid{grid-template-columns:1fr}.retention-input{align-items:flex-start;flex-direction:column}.retention-heading{align-items:stretch;flex-direction:column}}`]
})
// Ustawienia ogólne, retencja i okres odzyskiwania korzystają ze wspólnego formularza.
export class GeneralSettingsComponent implements OnInit,OnDestroy {
  @Input() initialPanel:'general'|'retention'|'buffer'='general';
  private http=inject(HttpClient);
  private url=environment.apiUrl+'/settings/general';
  activePanel:'general'|'retention'|'buffer'='general';
  choices:GeneralSettings['choices']=[];
  locationName='Warszawa';
  timeZoneId='Europe/Warsaw';
  original='Warszawa';
  reportDays=365;
  auditDays=180;
  dataBufferDays=3;
  modificationBufferDays=3;
  reportForever=false;
  auditForever=false;
  tableRetention:TableRetention[]=[];
  tableRetentionDirty=false;
  tableRetentionBusy=false;
  tableRetentionLoading=true;
  tableRetentionLoadFailed=false;
  tableRetentionMessage='';
  private originalSettings='';
  now=new Date();
  private clock=setInterval(()=>this.now=new Date(),30_000);
  loading=true;
  saving=false;
  message='';
  get dirty(){return this.serialized()!==this.originalSettings;}
  get validDays(){return (this.reportForever||(Number.isInteger(this.reportDays)&&this.reportDays>=1&&this.reportDays<=36500))&&(this.auditForever||(Number.isInteger(this.auditDays)&&this.auditDays>=1&&this.auditDays<=36500))&&Number.isInteger(this.dataBufferDays)&&this.dataBufferDays>=1&&this.dataBufferDays<=30&&Number.isInteger(this.modificationBufferDays)&&this.modificationBufferDays>=1&&this.modificationBufferDays<=365;}
  get validTableRetention(){return this.tableRetention.every(item=>item.mode!=='days'||Number.isInteger(item.days)&&item.days>=1&&item.days<=36500);}
  private serialized(){return JSON.stringify({locationName:this.locationName,timeZoneId:this.timeZoneId,reportRetentionDays:this.reportForever?null:this.reportDays,auditRetentionDays:this.auditForever?null:this.auditDays,dataBufferDays:this.dataBufferDays,modificationBufferDays:this.modificationBufferDays});}
  get currentTime(){try{return new Intl.DateTimeFormat('pl-PL',{timeZone:this.timeZoneId,dateStyle:'medium',timeStyle:'short'}).format(this.now);}catch{return '–';}}
  ngOnDestroy(){clearInterval(this.clock);}
  ngOnInit(){
    this.activePanel=this.initialPanel;
    this.loadTableRetention();
    this.http.get<GeneralSettings>(this.url).subscribe({next:settings=>{
      this.choices=settings.choices;this.locationName=settings.locationName;this.original=settings.locationName;this.timeZoneId=settings.timeZoneId;this.reportForever=settings.reportRetentionDays===null;this.auditForever=settings.auditRetentionDays===null;this.reportDays=settings.reportRetentionDays??365;this.auditDays=settings.auditRetentionDays??180;this.dataBufferDays=settings.dataBufferDays??3;this.modificationBufferDays=settings.modificationBufferDays??3;this.originalSettings=this.serialized();this.loading=false;
    },error:()=>{this.message='Nie udało się pobrać ustawień.';this.loading=false;}});
  }
  private loadTableRetention(){this.http.get<{defaultDays:number|null;tables:{tableId:string;name:string;hasOverride:boolean;retentionDays:number|null}[]}>(environment.apiUrl+'/admin/documents/retention').subscribe({next:result=>{this.tableRetention=result.tables.map(item=>({...item,mode:!item.hasOverride?'default':item.retentionDays===null?'forever':'days',days:item.retentionDays??30}));this.tableRetentionDirty=false;this.tableRetentionLoading=false;},error:()=>{this.tableRetentionLoadFailed=true;this.tableRetentionMessage='Nie udało się pobrać retencji tabel.';this.tableRetentionLoading=false;}});}
  saveTableRetention(){if(!this.validTableRetention||this.tableRetentionBusy)return;this.tableRetentionBusy=true;this.tableRetentionMessage='';this.http.put(environment.apiUrl+'/admin/documents/retention',this.tableRetention.map(item=>({tableId:item.tableId,hasOverride:item.mode!=='default',retentionDays:item.mode==='days'?Number(item.days):null}))).subscribe({next:()=>{this.tableRetentionDirty=false;this.tableRetentionMessage='Zapisano retencję dla tabel.';this.tableRetentionBusy=false;},error:error=>{this.tableRetentionMessage=error.error?.message||'Nie udało się zapisać retencji.';this.tableRetentionBusy=false;}});}
  save(){
    const selected=this.choices.find(choice=>choice.timeZoneId===this.timeZoneId);if(!selected||!this.locationName.trim()||this.locationName.trim().length>100||this.saving){this.message='Wpisz miejscowość i wybierz strefę czasową.';return;}
    this.saving=true;this.message='';
    this.locationName=this.locationName.trim();this.timeZoneId=selected.timeZoneId;
    this.http.put(this.url,JSON.parse(this.serialized())).subscribe({next:()=>{
      this.original=selected.locationName;this.originalSettings=this.serialized();this.now=new Date();this.message='Zapisano strefę czasową i retencję.';this.saving=false;
    },error:error=>{this.message=error.error?.message||'Nie udało się zapisać ustawienia.';this.saving=false;}});
  }
}
