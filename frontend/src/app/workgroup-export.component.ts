import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { environment } from '../environments/environment';
import { documentErrorMessage, downloadDocument } from './document-response';

interface GroupOption { id:string; name:string; memberCount:number; }
interface MemberPreview { headers:string[]; rows:string[][]; total:number; }

@Component({
  selector:'zl-workgroup-export', standalone:true, imports:[CommonModule,FormsModule],
  template:`
    <section class="members-export" aria-labelledby="members-export-title">
      <header>
        <div><h2 id="members-export-title">Członkowie grupy</h2><p>CSV zawiera aktywnych użytkowników wybranej grupy.</p></div>
        <button type="button" class="btn btn-primary" (click)="download()"
          [disabled]="!selectedGroup||!selectedColumns.length||downloading">{{downloading?'Pobieranie…':'Pobierz CSV'}}</button>
      </header>
      <label class="members-group">Grupa pracownicza
        <select class="form-select" [(ngModel)]="selectedGroup" (ngModelChange)="refreshPreview()" [disabled]="loadingGroups">
          <option value="">Wybierz grupę</option>
          <option *ngFor="let group of groups" [value]="group.id">{{group.name}} ({{group.memberCount}})</option>
        </select>
      </label>
      <p *ngIf="!loadingGroups&&!groups.length&&!error" class="members-empty">Nie ma jeszcze grup pracowniczych.</p>
      <details class="members-options">
        <summary>Ustawienia zaawansowane</summary>
        <fieldset>
          <legend>Kolumny w podglądzie i CSV</legend>
          <div class="members-fields">
            <label *ngFor="let column of columns">
              <input type="checkbox" [checked]="selectedColumns.includes(column.key)" (change)="toggleColumn(column.key)">
              {{column.name}}
            </label>
          </div>
        </fieldset>
        <label class="switch-option"><input type="checkbox" [(ngModel)]="showPreview" (ngModelChange)="refreshPreview()">
          <span>Wyświetl podgląd listy</span>
        </label>
      </details>
      <p *ngIf="!selectedColumns.length" class="members-empty">Wybierz co najmniej jedną kolumnę.</p>
      <p *ngIf="previewLoading" role="status" class="members-empty">Wczytuję podgląd…</p>
      <ng-container *ngIf="preview as result">
        <div class="members-preview table-responsive" *ngIf="result.rows.length; else emptyPreview">
          <table class="table table-sm align-middle mb-0">
            <caption class="caption-top">Podgląd: {{result.rows.length}} z {{result.total}} członków</caption>
            <thead><tr><th *ngFor="let header of result.headers" scope="col">{{header}}</th></tr></thead>
            <tbody><tr *ngFor="let row of result.rows"><td *ngFor="let cell of row">{{cell||'–'}}</td></tr></tbody>
          </table>
        </div>
        <ng-template #emptyPreview><p class="members-empty">Ta grupa nie ma aktywnych członków.</p></ng-template>
      </ng-container>
      <p *ngIf="error" class="alert alert-danger mb-0" role="alert">{{error}}</p>
    </section>
  `,
  styles:[`
    .members-export{display:grid;gap:16px;max-width:880px;padding:clamp(16px,3vw,26px);border:1px solid var(--line);border-radius:10px;background:var(--surface)}
    .members-export header{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:10px}
    .members-export h2{font-size:1.2rem;margin:0 0 4px}
    .members-export header p,.members-empty,caption{color:var(--muted);margin:0}
    .members-group{display:grid;gap:6px;max-width:26rem}
    .members-options{border:1px solid var(--line);border-radius:8px;background:var(--surface-muted);padding:10px 12px}
    .members-options summary{cursor:pointer;font-weight:600}
    .members-options fieldset{margin:12px 0}
    .members-options legend{font-size:.9rem;font-weight:600}
    .members-fields{display:flex;flex-wrap:wrap;gap:6px 18px}
    .members-fields label,.switch-option{display:flex;align-items:center;gap:6px}
    .members-preview{border:1px solid var(--line);border-radius:8px}
    .members-preview caption,.members-preview td,.members-preview th{padding:8px 12px}
    .members-preview tbody tr:last-child td{border-bottom:0}
  `]
})
export class WorkgroupExportComponent implements OnInit {
  private readonly http=inject(HttpClient);
  private readonly url=environment.apiUrl+'/admin/workgroups';
  readonly columns=[
    {key:'firstName',name:'Imię'},{key:'lastName',name:'Nazwisko'},
    {key:'department',name:'Dział'},{key:'position',name:'Stanowisko'},{key:'group',name:'Grupa pracownicza'}
  ];
  groups:GroupOption[]=[];
  selectedGroup='';
  selectedColumns=this.columns.map(column=>column.key);
  showPreview=true;
  preview:MemberPreview|null=null;
  loadingGroups=true;
  previewLoading=false;
  downloading=false;
  error='';
  private revision=0;

  ngOnInit(){
    this.http.get<GroupOption[]>(this.url).subscribe({
      next:groups=>{this.groups=groups;this.loadingGroups=false;},
      error:async error=>{this.loadingGroups=false;this.error=await documentErrorMessage(error,'Nie udało się wczytać grup.');}
    });
  }

  toggleColumn(key:string){
    const selected=new Set(this.selectedColumns);
    if(selected.has(key))selected.delete(key);
    else selected.add(key);
    this.selectedColumns=this.columns.map(column=>column.key).filter(column=>selected.has(column));
    this.refreshPreview();
  }

  refreshPreview(){
    // Stara odpowiedź nie może podmienić wyniku po zmianie grupy lub kolumn.
    const revision=++this.revision;
    this.preview=null;
    this.previewLoading=false;
    this.error='';
    if(!this.showPreview||!this.selectedGroup||!this.selectedColumns.length)return;
    this.previewLoading=true;
    this.http.get<MemberPreview>(this.memberUrl(),{params:{columns:this.selectedColumns.join(',')}}).subscribe({
      next:preview=>{if(revision===this.revision){this.preview=preview;this.previewLoading=false;}},
      error:async error=>{
        const message=await documentErrorMessage(error,'Nie udało się wczytać podglądu.');
        if(revision===this.revision){this.previewLoading=false;this.error=message;}
      }
    });
  }

  download(){
    if(!this.selectedGroup||!this.selectedColumns.length||this.downloading)return;
    this.downloading=true;
    this.error='';
    this.http.get(this.memberUrl(),{params:{columns:this.selectedColumns.join(','),download:true},responseType:'blob'}).subscribe({
      next:blob=>{downloadDocument(blob,'czlonkowie-grupy.csv');this.downloading=false;},
      error:async error=>{this.downloading=false;this.error=await documentErrorMessage(error,'Nie udało się pobrać CSV.');}
    });
  }

  private memberUrl(){return this.url+'/'+encodeURIComponent(this.selectedGroup)+'/members';}
}
