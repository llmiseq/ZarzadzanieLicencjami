import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, EventEmitter, Input, OnInit, Output, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { environment } from '../environments/environment';
import { WORKSPACE_MODULES } from './workspace-modules';
import { PERMISSION_GROUPS } from './employee-permissions';
import { ManagedTable, Workgroup, WorkgroupAccessTemplate } from './models';

type WorkgroupDraft = Omit<Workgroup, 'id'> & { id?: string };

@Component({
  selector:'zl-workgroups', standalone:true, imports:[CommonModule,FormsModule],
  template:`
    <section class="table-management-panel">
      <header class="management-toolbar group-toolbar">
        <div><strong>Grupy pracownicze</strong><span>{{groups.length}}</span></div>
        <button type="button" class="btn btn-outline-secondary" (click)="openEmployees.emit()">Użytkownicy</button>
      </header>
      <div class="group-layout">
      <aside class="group-list" aria-label="Grupy pracownicze">
        <div class="group-list-tools">
          <button type="button" class="btn btn-sm action-record" (click)="open()" [disabled]="busy">＋ Dodaj grupę</button>
        </div>
        <button *ngFor="let group of groups" type="button" class="group-item"
          [class.selected]="draft?.id===group.id" [attr.aria-current]="draft?.id===group.id?'true':null"
          (click)="open(group)" [disabled]="busy">
          <strong>{{group.name}}</strong><span>Członkowie: {{group.memberCount}}</span>
        </button>
        <p *ngIf="!groups.length&&!loading" class="group-empty">Nie ma jeszcze grup.</p>
      </aside>

      <form *ngIf="draft as group; else empty" class="group-form" (ngSubmit)="save(group)">
        <header class="group-form-header">
          <h2>{{group.id?'Edytuj grupę':'Nowa grupa'}}</h2>
        </header>
        <fieldset [disabled]="busy||loading">
          <div class="group-profile">
            <label>Nazwa<input class="form-control" [(ngModel)]="group.name" name="name" maxlength="100" required placeholder="np. Serwis"></label>
            <label>Opis <span class="group-muted">(opcjonalnie)</span><textarea class="form-control" [(ngModel)]="group.description" name="description" maxlength="300" rows="2"></textarea></label>
          </div>
          <details class="group-section" [open]="modulesOpen" (toggle)="modulesOpen=$any($event.target).open">
            <summary><strong>Widoczność modułów</strong><small>{{modules.length + (group.supportEnabled ? 1 : 0) - group.hiddenModules.length}} z {{modules.length + 1}} włączonych dla grupy</small></summary>
            <p>Przełączniki określają widoczność modułów dostępnych w aplikacji.</p>
            <div class="group-modules">
              <label *ngFor="let module of modules" class="group-module">
                <span><strong>{{module.label}}</strong><small>{{module.description}}</small></span>
                <span class="switch-option"><input type="checkbox" [checked]="!group.hiddenModules.includes(module.key)"
                  (change)="toggle(group.hiddenModules,module.key)" [attr.aria-label]="module.label"></span>
              </label>
              <label class="group-module">
                <span><strong>Kontakt z administratorem</strong><small>Wyświetla kontakt i pozwala wysyłać zgłoszenia.</small></span>
                <span class="switch-option"><input type="checkbox" [(ngModel)]="group.supportEnabled" name="supportEnabled"
                  aria-label="Kontakt z administratorem"></span>
              </label>
            </div>
          </details>
          <details class="group-section" [open]="advancedOpen" (toggle)="advancedOpen=$any($event.target).open">
            <summary><strong>Zaawansowane</strong>
              <small *ngIf="group.accessTemplate as template; else noTemplate">Tabele {{template.tableIds.length}} · Uprawnienia {{template.permissions.length}}</small>
              <ng-template #noTemplate><small>Szablon uprawnień</small></ng-template>
            </summary>
            <p>Przy dodawaniu użytkownika szablon uzupełnia dostęp do tabel i funkcji. Każdy wybór można zmienić przed zapisem.</p>
            <label class="group-template-switch">
              <span class="switch-option"><input type="checkbox" [checked]="!!group.accessTemplate"
                (change)="setTemplateEnabled(group, $any($event.target).checked)"></span>
              <strong>Używaj szablonu uprawnień</strong>
            </label>
            <div *ngIf="group.accessTemplate as template" class="group-template-grid">
              <section class="group-template-panel" aria-label="Tabele w szablonie">
                <div class="group-template-heading">
                  <h3>Tabele</h3>
                  <label *ngIf="tables.length" class="group-check">
                    <input type="checkbox" [checked]="tables.length===template.tableIds.length"
                      [indeterminate]="template.tableIds.length>0&&template.tableIds.length<tables.length"
                      (change)="template.tableIds=$any($event.target).checked ? tableIds : []">
                    <span>Wszystkie</span>
                  </label>
                </div>
                <p>Dostęp obejmuje wszystkie kolumny. Wyjątki ustawisz w profilu użytkownika.</p>
                <div *ngIf="tables.length; else noTables" class="access-selection-list group-table-choices">
                  <label *ngFor="let table of tables" class="access-selection-choice">
                    <input type="checkbox" [checked]="template.tableIds.includes(table.id)" (change)="toggle(template.tableIds,table.id)">
                    <span class="access-selection-name"><strong>{{table.name}}</strong></span>
                  </label>
                </div>
                <ng-template #noTables><p>Brak tabel do przydzielenia.</p></ng-template>
              </section>
              <section class="group-template-panel" aria-label="Funkcje w szablonie">
                <div class="group-template-heading"><h3>Uprawnienia</h3></div>
                <details *ngFor="let subgroup of permissionGroups" class="group-permissions">
                  <summary><strong>{{subgroup.label}}</strong><small>{{permissionCount(template,subgroup.keys)}} z {{subgroup.keys.length}}</small></summary>
                  <label class="group-check">
                    <input type="checkbox" [checked]="permissionCount(template,subgroup.keys)===subgroup.keys.length"
                      [indeterminate]="permissionCount(template,subgroup.keys)>0&&permissionCount(template,subgroup.keys)<subgroup.keys.length"
                      (change)="setPermissions(template,subgroup.keys,$any($event.target).checked)">
                    <strong>Wszystkie w sekcji</strong>
                  </label>
                  <label *ngFor="let permission of subgroup.keys" class="group-check">
                    <input type="checkbox" [checked]="template.permissions.includes(permission[0])"
                      (change)="toggle(template.permissions,permission[0])">
                    <span>{{permission[1]}}</span>
                  </label>
                </details>
              </section>
            </div>
          </details>
        </fieldset>
        <p *ngIf="error" role="alert" class="alert alert-danger group-error">{{error}}</p>
        <footer>
          <span *ngIf="saved" role="status" class="group-saved">Zapisano grupę.</span>
          <button type="submit" class="btn btn-primary" [disabled]="busy||loading||!group.name.trim()">{{busy?'Zapisywanie…':'Zapisz grupę'}}</button>
        </footer>
      </form>
      <ng-template #empty><p class="hint-box group-placeholder">{{loading?'Wczytuję grupy…':'Wybierz grupę z listy lub dodaj nową.'}}</p></ng-template>
      </div>
    </section>
    <p *ngIf="error&&!draft" role="alert" class="alert alert-danger">{{error}}</p>
  `,
  styleUrl:'./workgroups.component.css'
})
export class WorkgroupsComponent implements OnInit {
  @Input() tables: ManagedTable[] = [];
  @Output() openEmployees=new EventEmitter<void>();
  readonly modules=WORKSPACE_MODULES;
  readonly permissionGroups=PERMISSION_GROUPS;
  private readonly http=inject(HttpClient);
  private readonly url=environment.apiUrl+'/admin/workgroups';
  groups:Workgroup[]=[];
  draft:WorkgroupDraft|null=null;
  advancedOpen=false;
  modulesOpen=false;
  loading=false;
  busy=false;
  saved=false;
  error='';

  ngOnInit(){
    this.loading=true;
    this.http.get<Workgroup[]>(this.url).subscribe({
      next:groups=>{
        this.groups=groups;
        this.loading=false;
        if(!groups.length&&!this.draft)this.open();
      },
      error:error=>{this.loading=false;this.fail(error);}
    });
  }

  open(group?:Workgroup){
    this.error='';
    this.saved=false;
    this.advancedOpen=false;
    this.modulesOpen=false;
    this.draft=group?structuredClone(group):{name:'',description:'',hiddenModules:[],supportEnabled:true,memberCount:0,accessTemplate:null};
  }

  toggle(values:string[],id:string){
    const index=values.indexOf(id);
    if(index<0)values.push(id);
    else values.splice(index,1);
  }

  get tableIds(){return this.tables.map(table=>table.id);}

  setTemplateEnabled(group:WorkgroupDraft, enabled:boolean){
    group.accessTemplate=enabled ? {tableIds:[],permissions:[]} : null;
  }

  permissionCount(template:WorkgroupAccessTemplate, keys:[string,string][]){
    return keys.filter(([key])=>template.permissions.includes(key)).length;
  }

  setPermissions(template:WorkgroupAccessTemplate, keys:[string,string][], enabled:boolean){
    const selected=new Set(template.permissions);
    for(const [key] of keys){
      if(enabled)selected.add(key);
      else selected.delete(key);
    }
    template.permissions=[...selected];
  }

  save(group:WorkgroupDraft){
    if(this.busy||this.loading||!group.name.trim())return;
    this.busy=true;
    this.saved=false;
    this.error='';
    const {name,description,hiddenModules,supportEnabled,accessTemplate}=group;
    const body={name,description,hiddenModules,supportEnabled,accessTemplate};
    const request=group.id?this.http.put<Workgroup>(this.url+'/'+group.id,body)
      :this.http.post<Workgroup>(this.url,body);
    request.subscribe({
      next:value=>{
        this.groups=[...this.groups.filter(item=>item.id!==value.id),value].sort((a,b)=>a.name.localeCompare(b.name,'pl'));
        this.busy=false;
        this.draft=structuredClone(value);
        this.saved=true;
      },
      error:error=>{this.busy=false;this.fail(error);}
    });
  }

  private fail(error:{error?:{message?:string}}){this.error=error.error?.message||'Nie udało się wykonać operacji na grupie.';}
}
