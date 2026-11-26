import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, EventEmitter, OnInit, Output, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { environment } from '../environments/environment';
import { WORKSPACE_MODULES } from './workspace-modules';

interface Workgroup {
  id?: string;
  name: string;
  description: string;
  hiddenModules: string[];
  supportEnabled: boolean;
  memberCount: number;
}

@Component({
  selector:'zl-workgroups', standalone:true, imports:[CommonModule,FormsModule],
  template:`
    <section class="group-layout">
      <aside class="group-list" aria-label="Grupy pracownicze">
        <div class="group-list-tools">
          <h2>Grupy</h2>
          <button type="button" class="btn btn-sm btn-primary" (click)="open()" [disabled]="busy">＋ Dodaj grupę</button>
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
          <div><p class="eyebrow">GRUPY PRACOWNICZE</p><h2>{{group.id?group.name||'Edytuj grupę':'Nowa grupa'}}</h2></div>
          <button type="button" class="btn btn-sm btn-outline-secondary" (click)="openEmployees.emit()">Użytkownicy</button>
        </header>
        <fieldset [disabled]="busy||loading">
          <div class="group-profile">
            <label>Nazwa<input class="form-control" [(ngModel)]="group.name" name="name" maxlength="100" required placeholder="np. Serwis"></label>
            <label>Opis <span class="group-muted">(opcjonalnie)</span><textarea class="form-control" [(ngModel)]="group.description" name="description" maxlength="300" rows="2"></textarea></label>
          </div>
          <section aria-labelledby="group-modules-title">
            <div class="group-module-intro"><h3 id="group-modules-title">Widoczność modułów</h3>
              <p>Grupa może ukryć moduł włączony dla całej aplikacji. Tabele i uprawnienia ustawisz w profilu użytkownika.</p>
            </div>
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
          </section>
        </fieldset>
        <footer>
          <span *ngIf="saved" role="status" class="group-saved">Zapisano grupę.</span>
          <button type="submit" class="btn btn-primary" [disabled]="busy||loading||!group.name.trim()">{{busy?'Zapisywanie…':'Zapisz grupę'}}</button>
        </footer>
      </form>
      <ng-template #empty><p class="hint-box group-placeholder">{{loading?'Wczytuję grupy…':'Wybierz grupę z listy lub dodaj nową.'}}</p></ng-template>
    </section>
    <p *ngIf="error" role="alert" class="alert alert-danger">{{error}}</p>
  `,
  styleUrl:'./workgroups.component.css'
})
export class WorkgroupsComponent implements OnInit {
  @Output() openEmployees=new EventEmitter<void>();
  readonly modules=WORKSPACE_MODULES;
  private readonly http=inject(HttpClient);
  private readonly url=environment.apiUrl+'/admin/workgroups';
  groups:Workgroup[]=[];
  draft:Workgroup|null=null;
  loading=false;
  busy=false;
  saved=false;
  error='';

  ngOnInit(){
    this.loading=true;
    this.http.get<Workgroup[]>(this.url).subscribe({
      next:groups=>{this.groups=groups;this.loading=false;},
      error:error=>{this.loading=false;this.fail(error);}
    });
  }

  open(group?:Workgroup){
    this.error='';
    this.saved=false;
    this.draft=group?structuredClone(group):{name:'',description:'',hiddenModules:[],supportEnabled:true,memberCount:0};
  }

  toggle(values:string[],id:string){
    const index=values.indexOf(id);
    if(index<0)values.push(id);
    else values.splice(index,1);
  }

  save(group:Workgroup){
    if(this.busy||this.loading||!group.name.trim())return;
    this.busy=true;
    this.saved=false;
    this.error='';
    const {name,description,hiddenModules,supportEnabled}=group;
    const body={name,description,hiddenModules,supportEnabled};
    const request=group.id?this.http.put<Workgroup>(this.url+'/'+group.id,body)
      :this.http.post<Workgroup>(this.url,body);
    request.subscribe({
      next:value=>{
        this.groups=[...this.groups.filter(item=>item.id!==value.id),value].sort((a,b)=>a.name.localeCompare(b.name,'pl'));
        this.busy=false;
        this.open(value);
        this.saved=true;
      },
      error:error=>{this.busy=false;this.fail(error);}
    });
  }

  private fail(error:{error?:{message?:string}}){this.error=error.error?.message||'Nie udało się wykonać operacji na grupie.';}
}
