import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, Input, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { environment } from '../environments/environment';
import type { Employee, ManagedTable } from './models';
import { WORKSPACE_MODULES } from './workspace-modules';

interface Workgroup {
  id?: string;
  name: string;
  description: string;
  tableIds: string[];
  hiddenModules: string[];
  permissions: string[];
  supportEnabled: boolean;
  topics: {name:string; enabled:boolean}[] | null;
}

@Component({
  selector:'zl-workgroups', standalone:true, imports:[CommonModule,FormsModule],
  template:`
  <section class="workgroups">
    <aside class="workgroups-list" aria-label="Grupy pracownicze">
      <button type="button" class="btn btn-primary" (click)="open()" [disabled]="busy">＋ Dodaj grupę</button>
      <button *ngFor="let group of groups" type="button" class="workgroups-item"
        [class.selected]="draft?.id===group.id" (click)="open(group)" [disabled]="busy">
        <strong>{{group.name}}</strong><small>{{group.tableIds.length}} przypisanych tabel</small>
      </button>
      <p *ngIf="!groups.length&&!loading" class="empty-small">Nie ma jeszcze grup.</p>
    </aside>

    <form *ngIf="draft as group; else empty" class="workgroups-form" (ngSubmit)="save(group)">
      <h2>{{group.id?'Ustawienia grupy':'Nowa grupa'}}</h2>
      <fieldset [disabled]="busy||loading">
        <label>Nazwa<input class="form-control" [(ngModel)]="group.name" name="name" maxlength="100" required></label>
        <label>Opis<textarea class="form-control" [(ngModel)]="group.description" name="description" maxlength="300" rows="2"></textarea></label>

        <details open>
          <summary>Przypisane tabele</summary>
          <p>Tę samą tabelę możesz przypisać więcej niż jednej grupie.</p>
          <label *ngFor="let table of tables" class="workgroups-option">
            <input type="checkbox" [checked]="group.tableIds.includes(table.id)" (change)="toggle(group.tableIds,table.id)">
            {{table.name}}
          </label>
          <p *ngIf="!tables.length">Brak aktywnych tabel.</p>
        </details>
        <details open>
          <summary>Uprawnienia członków</summary>
          <p>Te uprawnienia obowiązują w tabelach grupy. Własne ograniczenia kolumn użytkownika nadal obowiązują.</p>
          <label *ngFor="let permission of permissions" class="workgroups-option">
            <input type="checkbox" [checked]="group.permissions.includes(permission.key)" (change)="toggle(group.permissions,permission.key)">
            {{permission.label}}
          </label>
        </details>
        <details>
          <summary>Widoczność modułów</summary>
          <p>Grupa może dodatkowo ukryć moduł włączony dla całej aplikacji.</p>
          <label *ngFor="let module of modules" class="workgroups-option">
            <input type="checkbox" [checked]="!group.hiddenModules.includes(module.key)" (change)="toggle(group.hiddenModules,module.key)">
            {{module.label}}
          </label>
        </details>
        <details>
          <summary>Kontakt z administratorem</summary>
          <label class="workgroups-option">
            <input type="checkbox" [(ngModel)]="group.supportEnabled" name="supportEnabled"> Udostępnij kontakt tej grupie
          </label>
          <ng-container *ngIf="group.supportEnabled">
            <label class="workgroups-option">
              <input type="checkbox" [checked]="group.topics!==null" (change)="group.topics=group.topics===null?[{name:'Pytanie',enabled:true}]:null">
              Używaj własnych tematów rozmów
            </label>
            <ng-container *ngIf="group.topics as topics">
              <div *ngFor="let topic of topics; let i=index" class="workgroups-topic">
                <input class="form-control" [(ngModel)]="topic.name" [name]="'topic'+i" maxlength="80" [attr.aria-label]="'Temat '+(i+1)" required>
                <label class="workgroups-option"><input type="checkbox" [(ngModel)]="topic.enabled" [name]="'topicEnabled'+i"> Aktywny</label>
                <button type="button" class="btn btn-sm btn-outline-danger" (click)="topics.splice(i,1)">Usuń</button>
              </div>
              <button type="button" class="btn btn-sm btn-outline-primary" [disabled]="topics.length>=30"
                (click)="topics.push({name:'',enabled:true})">Dodaj temat</button>
            </ng-container>
          </ng-container>
        </details>

        <details>
          <summary>Członkowie grupy</summary>
          <p>Jedno konto należy do jednej grupy. Wybór użytkownika z innej grupy przeniesie go po zapisaniu. Odpięcie użytkownika przywraca jego indywidualne przydziały.</p>
          <label *ngFor="let employee of employees" class="workgroups-option">
            <input type="checkbox" [checked]="memberIds.includes(employee.id)" (change)="toggle(memberIds,employee.id)">
            {{employee.firstName}} {{employee.lastName}}
            <small *ngIf="employee.workgroupId&&employee.workgroupId!==group.id">({{groupName(employee.workgroupId)}})</small>
          </label>
          <p *ngIf="!employees.length">Brak aktywnych użytkowników.</p>
        </details>
      </fieldset>
      <footer><button type="submit" class="btn btn-primary" [disabled]="busy||loading||!group.name.trim()">Zapisz grupę</button></footer>
    </form>
    <ng-template #empty><p class="hint-box">{{loading?'Wczytuję grupy…':'Wybierz grupę lub dodaj nową.'}}</p></ng-template>
  </section>
  <p *ngIf="error" role="alert" class="alert alert-danger">{{error}}</p>
  <p *ngIf="saved" role="status" class="alert alert-success">Zapisano grupę.</p>
  `,
  styles:[`
    .workgroups{display:grid;grid-template-columns:minmax(180px,255px) minmax(0,1fr);gap:16px;margin-bottom:16px}
    .workgroups-list,.workgroups-form,.workgroups-form fieldset{display:grid;gap:12px;align-content:start;min-width:0}
    .workgroups-form{padding:20px;border:1px solid var(--line);border-radius:10px;background:var(--surface)}
    .workgroups-form h2{font-size:1.15rem;margin:0}
    .workgroups-item,.workgroups-form details{padding:12px;border:1px solid var(--line);border-radius:8px;background:var(--surface);color:var(--ink)}
    .workgroups-item{display:grid;text-align:left;gap:4px}.workgroups-item.selected{border-color:var(--accent)}
    .workgroups small,.workgroups-form details p{color:var(--muted)}
    .workgroups-form summary{cursor:pointer;font-weight:600}.workgroups-form details[open] summary{margin-bottom:8px}
    .workgroups-option{display:flex;align-items:center;gap:8px;margin:5px 0}.workgroups-topic{display:flex;flex-wrap:wrap;align-items:center;gap:8px;margin-bottom:8px}
    .workgroups-topic .form-control{flex:1 1 160px}.workgroups-form footer{display:flex;justify-content:flex-end}
    @media(max-width:680px){.workgroups{grid-template-columns:1fr}}
  `]
})
export class WorkgroupsComponent implements OnInit {
  @Input() tables:ManagedTable[]=[];
  readonly modules=WORKSPACE_MODULES;
  readonly permissions=[
    {key:'records.create',label:'Dodawanie rekordów'},
    {key:'records.edit',label:'Edycja rekordów'},
    {key:'records.archive',label:'Archiwizacja rekordów'},
    {key:'records.delete',label:'Usuwanie rekordów'},
    {key:'records.restore',label:'Przywracanie z bufora'},
    {key:'records.history',label:'Historia rekordów'},
    {key:'export.csv',label:'Eksport CSV'},
    {key:'export.pdf',label:'Raport PDF'},
    {key:'export.expert',label:'Raport łączący tabele'},
    {key:'notifications.view',label:'Podgląd powiadomień'}
  ];
  private readonly http=inject(HttpClient);
  private readonly url=environment.apiUrl+'/admin';
  groups:Workgroup[]=[];
  employees:Employee[]=[];
  draft:Workgroup|null=null;
  memberIds:string[]=[];
  loading=false;
  busy=false;
  saved=false;
  error='';

  ngOnInit(){this.load();}

  private load(selectId?:string){
    this.loading=true;
    forkJoin({
      groups:this.http.get<Workgroup[]>(this.url+'/workgroups'),
      employees:this.http.get<Employee[]>(this.url+'/employees')
    }).subscribe({
      next:({groups,employees})=>{
        this.groups=groups;
        this.employees=employees;
        this.loading=false;
        const selected=groups.find(group=>group.id===selectId);
        if(selected){this.open(selected);this.saved=true;}
      },
      error:error=>{this.loading=false;this.fail(error);}
    });
  }

  open(group?:Workgroup){
    this.error='';
    this.saved=false;
    this.draft=group?structuredClone(group):{name:'',description:'',tableIds:[],hiddenModules:[],permissions:[],supportEnabled:true,topics:null};
    this.memberIds=group?this.employees.filter(employee=>employee.workgroupId===group.id).map(employee=>employee.id):[];
  }

  groupName(id:string){return this.groups.find(group=>group.id===id)?.name||'Inna grupa';}

  toggle(values:string[],id:string){
    const index=values.indexOf(id);
    if(index<0)values.push(id);
    else values.splice(index,1);
  }

  save(group:Workgroup){
    if(this.busy||!group.name.trim())return;
    this.busy=true;
    this.saved=false;
    this.error='';
    const body={...group,memberIds:this.memberIds};
    const request=group.id?this.http.put<Workgroup>(this.url+'/workgroups/'+group.id,body)
      :this.http.post<Workgroup>(this.url+'/workgroups',body);
    request.subscribe({
      next:value=>{this.busy=false;this.load(value.id);},
      error:error=>{this.busy=false;this.fail(error);}
    });
  }

  private fail(error:{error?:{message?:string}}){this.error=error.error?.message||'Nie udało się wykonać operacji na grupie.';}
}
