import { Component, Input, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeUrl } from '@angular/platform-browser';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom, timeout } from 'rxjs';
import { environment } from '../environments/environment';
import { documentErrorMessage, downloadDocument, requirePdf } from './document-response';

interface DocumentItem { id:string; title:string; signature:string; created:string; tables:string[]; employee:string; isLog?:boolean; }
interface DocumentGroup { table:string; documents:DocumentItem[]; }

@Component({
  selector:'zl-admin-archive',standalone:true,imports:[CommonModule,FormsModule],
  template:`
  <section class="archive-intro"><div><div class="eyebrow">{{isAdmin?'ARCHIWUM ADMINISTRACYJNE':'DOSTĘP PRZYDZIELONY PRZEZ ADMINISTRATORA'}}</div><h2>Archiwum dokumentów</h2><p>Raporty są pogrupowane według tabel, których dotyczą. Czas przechowywania ustawia administrator.</p></div><span class="archive-count">{{documents.length}} dokumentów</span></section>
  <section class="archive-panel"><div class="panel-heading"><div><h3>Zapisane dokumenty</h3><p>Raporty tabel i dzienniki zdarzeń są rozdzielone. Raport wielotabelowy pojawi się przy każdej tabeli, której dotyczy.</p></div><label class="search-label">Szukaj<input class="form-control" [(ngModel)]="search" placeholder="Tytuł, sygnatura lub tabela"></label><button type="button" class="btn btn-sm btn-outline-secondary" [disabled]="loading" (click)="reload()">Odśwież</button></div>
    <div class="archive-switch" role="group" aria-label="Rodzaj dokumentów"><button type="button" [class.active]="archiveView==='tables'" [attr.aria-pressed]="archiveView==='tables'" (click)="archiveView='tables';tableFilter=''">Tabele <span>{{tableDocuments.length}}</span></button><button type="button" [class.active]="archiveView==='logs'" [attr.aria-pressed]="archiveView==='logs'" (click)="archiveView='logs';tableFilter=''">Logi <span>{{logDocuments.length}}</span></button><button type="button" [class.active]="archiveView==='all'" [attr.aria-pressed]="archiveView==='all'" (click)="archiveView='all';tableFilter=''">Wszystko <span>{{documents.length}}</span></button></div>
    <label *ngIf="archiveView==='tables'" class="table-filter">Pokaż tabelę<select class="form-select" [(ngModel)]="tableFilter"><option value="">Wszystkie tabele</option><option *ngFor="let table of tableNames" [value]="table">{{table}}</option></select></label>
    <div *ngIf="documentsLoadFailed" class="archive-error"><p role="alert">{{documentMessage}}</p><button type="button" class="btn btn-sm btn-outline-secondary" (click)="reload()">Spróbuj ponownie</button></div><div class="document-groups"><div *ngIf="loading" class="archive-loading" role="status" aria-label="Wczytywanie archiwum"><div *ngFor="let row of [1,2,3]" class="archive-skeleton"><span></span><i></i><i></i></div></div><section class="document-group" *ngFor="let group of groupedDocuments; trackBy: trackGroup"><h4>{{group.table}} <small>{{group.documents.length}} dokumentów</small></h4><article class="document-row" *ngFor="let doc of group.documents; trackBy: trackDocument"><div class="document-main"><strong>{{doc.title}}</strong><small>{{doc.signature}} · zapisano {{formatCreated(doc.created)}}</small><small>Tabele: {{doc.tables.join(', ')||'–'}} · {{doc.employee}}</small></div><div class="document-actions"><button type="button" *ngIf="canPreviewDocument(doc)" class="btn btn-sm btn-outline-primary" (click)="preview(doc)">Podgląd</button><button type="button" *ngIf="canDownloadDocument(doc)" class="btn btn-sm btn-outline-secondary" (click)="download(doc)">Pobierz PDF</button><button type="button" *ngIf="isAdmin" class="btn btn-sm btn-outline-danger" [disabled]="removingDocumentId!==null" (click)="remove(doc)" data-action-control="delete"><span class="action-control-label">Usuń</span><span class="action-control-icon" aria-hidden="true">🗑︎</span></button></div></article></section><p *ngIf="!loading&&!documentsLoadFailed&&!filteredDocuments.length" class="empty">{{documents.length?'Brak dokumentów pasujących do wyboru.':'Archiwum jest puste.'}}</p></div>
    <p *ngIf="!documentsLoadFailed&&documentMessage" class="status" aria-live="polite">{{documentMessage}}</p>
  </section>
  <div *ngIf="previewDocument" class="pdf-preview-backdrop" role="dialog" aria-modal="true" [attr.aria-label]="'Podgląd dokumentu '+previewDocument.title"><section class="pdf-preview"><header><div><small>Podgląd dokumentu</small><h2>{{previewDocument.title}}</h2><span>{{previewDocument.signature}}</span></div><div class="preview-tools"><button *ngIf="canDownloadDocument(previewDocument)" class="btn btn-sm btn-primary" (click)="download(previewDocument)">Pobierz PDF</button><button class="btn btn-sm btn-outline-secondary" (click)="closePreview()" aria-label="Zamknij podgląd">×</button></div></header><div class="pdf-preview-body pdf-link-preview"><p *ngIf="previewBusy" class="empty">Przygotowywanie podglądu…</p><p *ngIf="previewError" class="alert alert-danger" role="alert">{{previewError}}</p><div *ngIf="previewUrl" class="pdf-ready-card"><span aria-hidden="true">PDF</span><h3>Dokument gotowy</h3><p>Otwórz go w nowej karcie, aby obejrzeć strony w czytniku PDF przeglądarki.</p><a class="btn btn-primary" [href]="previewUrl" target="_blank" rel="noopener noreferrer">Otwórz podgląd PDF ↗</a></div></div></section></div>`,
  styles:[`.archive-intro,.archive-panel{background:var(--surface);border:1px solid var(--line);border-radius:5px;margin:16px 0;padding:clamp(16px,2.5vw,26px)}.archive-intro{display:flex;justify-content:space-between;align-items:center;gap:16px}.archive-intro h2{font-size:21px;margin:4px 0}.archive-intro p,.panel-heading p{margin:0;color:var(--muted)}.eyebrow{font-size:11px;letter-spacing:.12em;font-weight:700;color:var(--muted)}.archive-count{white-space:nowrap;padding:8px 12px;background:var(--bs-tertiary-bg);border-radius:4px}.panel-heading{display:flex;justify-content:space-between;align-items:center;gap:16px;margin-bottom:14px}.panel-heading h3{font-size:17px;margin:0 0 5px}.panel-heading p{font-size:13px}.search-label,.table-filter{display:grid;gap:5px;width:min(100%,300px);font-size:12px;color:var(--muted)}.table-filter{margin:0 0 14px}.archive-switch{display:inline-flex;flex-wrap:wrap;gap:4px;padding:4px;margin:0 0 14px;border:1px solid var(--line);border-radius:8px;background:var(--surface-muted)}.archive-switch button{display:flex;align-items:center;gap:8px;padding:8px 13px;border:0;border-radius:6px;background:transparent;color:var(--muted);font-weight:600}.archive-switch button.active{background:var(--bs-primary);color:#fff}.archive-switch button span{font-size:11px;opacity:.8}.document-group{border-top:1px solid var(--line);padding-top:14px;margin-top:14px}.document-group h4{font-size:15px;margin:0 0 4px}.document-group h4 small{font-size:12px;color:var(--muted);font-weight:400;margin-left:6px}.document-row{display:flex;justify-content:space-between;align-items:center;gap:16px;border-top:1px solid var(--line);padding:14px 0}.document-main{display:grid;gap:4px;min-width:0}.document-main strong{overflow-wrap:anywhere}.document-main small{color:var(--muted);overflow-wrap:anywhere}.document-actions{display:flex;gap:8px;flex-shrink:0}.empty,.status{color:var(--muted);margin:12px 0 0}.status{min-height:20px}.document-groups{min-height:260px;max-height:min(68vh,720px);overflow:auto;overscroll-behavior:contain;scrollbar-gutter:stable}.archive-loading{min-height:260px;display:grid;align-content:start;gap:12px;padding:10px 0}.archive-skeleton{display:grid;grid-template-columns:minmax(140px,1fr) minmax(90px,.28fr) minmax(72px,.2fr);gap:16px;align-items:center;padding:14px;border:1px solid var(--line);border-radius:6px;background:var(--surface-muted)}.archive-skeleton span,.archive-skeleton i{height:12px;border-radius:8px;background:linear-gradient(90deg,var(--line) 20%,var(--surface) 45%,var(--line) 70%);background-size:220% 100%;animation:archive-shimmer 1.25s ease-in-out infinite}.archive-skeleton span{width:52%}.archive-skeleton i:nth-child(2){width:88%}.archive-skeleton i:nth-child(3){width:70%}@keyframes archive-shimmer{to{background-position-x:-220%}}@media(prefers-reduced-motion:reduce){.archive-skeleton span,.archive-skeleton i{animation:none}}.pdf-preview-backdrop{position:fixed;inset:0;z-index:1200;background:#101820c9;display:grid;place-items:center;padding:2vh 2vw}.pdf-preview{width:min(var(--dialog-wide-width),100%);height:96dvh;background:var(--surface);border:1px solid var(--line);border-radius:6px;display:flex;flex-direction:column;overflow:hidden}.pdf-preview>header{display:flex;justify-content:space-between;align-items:center;gap:16px;padding:14px 18px;border-bottom:1px solid var(--line)}.pdf-preview header small,.pdf-preview header span{color:var(--muted)}.pdf-preview header h2{font-size:17px;margin:3px 0}.preview-tools{display:flex;align-items:center;gap:8px;flex-wrap:wrap}.preview-tools>span{min-width:48px;text-align:center;font-size:13px}.pdf-preview-body{flex:1;min-height:0;overflow:auto;background:#59616b;display:flex;justify-content:center;align-items:flex-start}.pdf-preview-body{align-items:center}.pdf-ready-card{text-align:center;max-width:520px;padding:clamp(22px,5vw,48px);margin:auto;background:var(--surface);border:1px solid var(--line);border-radius:12px}.pdf-ready-card>span{display:grid;place-items:center;margin:0 auto 16px;width:58px;height:70px;background:#eaf1fb;color:#315f88;border-radius:8px;font-weight:800}.pdf-ready-card p{color:var(--muted);margin:12px 0 20px}.pdf-ready-card a:focus-visible{outline:3px solid #8b5cf6;outline-offset:3px}.archive-error{color:#b42318}@media(max-width:650px){.panel-heading{align-items:stretch;flex-direction:column}.document-row{align-items:flex-start;flex-direction:column}.archive-intro{align-items:flex-start;flex-direction:column}.document-actions{width:100%;flex-wrap:wrap}.archive-switch{width:100%}.archive-switch button{flex:1;justify-content:center}.pdf-preview-backdrop{padding:0}.pdf-preview{height:100vh;width:100vw;border-radius:0}.pdf-preview>header{align-items:flex-start;flex-direction:column}.preview-tools{width:100%}}`]
})
// Lista dokumentów, podgląd i pobieranie korzystają z osobnych uprawnień.
export class AdminArchiveComponent implements OnInit,OnDestroy {
  @Input() isAdmin=false;
  @Input() permissions:string[]=[];
  @Input() timeZoneId='Europe/Warsaw';
  private http=inject(HttpClient);
  private sanitizer=inject(DomSanitizer);
  private adminUrl=environment.apiUrl+'/admin';
  private reportUrl=environment.apiUrl+'/reports';
  documents:DocumentItem[]=[];
  search='';
  archiveView:'tables'|'logs'|'all'='all';
  tableFilter='';
  loading=true;
  documentsLoadFailed=false;
  documentMessage='';
  previewDocument:DocumentItem|null=null;
  previewUrl:SafeUrl|null=null;
  previewBusy=false;
  previewError='';
  private previewGeneration=0;
  removingDocumentId:string|null=null;
  private previewObjectUrl='';
  isLogDocument(item:DocumentItem){return item.isLog??(item.tables.length===0);}
  get logDocuments(){return this.documents.filter(item=>this.isLogDocument(item));}
  get tableDocuments(){return this.documents.filter(item=>item.tables.length>0&&!this.isLogDocument(item));}
  get tableNames(){return [...new Set(this.tableDocuments.flatMap(item=>item.tables))].sort((a,b)=>a.localeCompare(b,'pl'));}
  get filteredDocuments(){const query=this.search.trim().toLocaleLowerCase();return this.documents.filter(item=>{const category=this.archiveView==='all'||(this.archiveView==='logs'?this.isLogDocument(item):item.tables.length>0&&!this.isLogDocument(item));const tableMatch=this.archiveView!=='tables'||!this.tableFilter||item.tables.includes(this.tableFilter);return category&&tableMatch&&(!query||[item.title,item.signature,...item.tables].join(' ').toLocaleLowerCase().includes(query));});}
  get canPreview(){return this.isAdmin||this.permissions.includes('archive.documents.preview')||this.permissions.includes('archive.documents.download')||this.permissions.includes('archive.documents');}
  get canDownload(){return this.isAdmin||this.permissions.includes('archive.documents.download')||this.permissions.includes('archive.documents');}
  canPreviewDocument(document:DocumentItem){return this.isLogDocument(document)?this.canReadLogs:this.canPreview;}
  canDownloadDocument(document:DocumentItem){return this.isLogDocument(document)?this.canReadLogs:this.canDownload;}
  private get canReadLogs(){return this.isAdmin||this.permissions.includes('archive.logs');}
  formatCreated(value:string){const date=new Date(value);return Number.isNaN(date.getTime())?value:new Intl.DateTimeFormat('pl-PL',{timeZone:this.timeZoneId,day:'2-digit',month:'2-digit',year:'numeric',hour:'2-digit',minute:'2-digit'}).format(date);}
  get groupedDocuments():DocumentGroup[]{const groups=new Map<string,DocumentItem[]>();for(const document of this.filteredDocuments){const names=this.isLogDocument(document)?['Dzienniki zdarzeń']:document.tables.length?document.tables:['Pozostałe dokumenty'];for(const name of names){const items=groups.get(name)||[];items.push(document);groups.set(name,items);}}return [...groups].sort(([a],[b])=>a.localeCompare(b,'pl')).map(([table,documents])=>({table,documents}));}
  trackGroup(_index:number,group:DocumentGroup){return group.table;}
  trackDocument(_index:number,document:DocumentItem){return document.id;}
  ngOnInit(){this.reload();}
  ngOnDestroy(){this.closePreview();}
  async reload(){
    this.loading=true;
    this.documentsLoadFailed=false;this.documentMessage='';
    try{this.documents=await firstValueFrom(this.http.get<DocumentItem[]>(this.adminUrl+'/documents').pipe(timeout(15_000)));}
    catch(error){this.documents=[];this.documentsLoadFailed=true;this.documentMessage=await documentErrorMessage(error,'Nie udało się pobrać archiwum dokumentów.');}
    this.loading=false;
  }
  async download(document:DocumentItem){
    this.documentMessage='';
    try{
      const response=await firstValueFrom(this.http.get(this.reportUrl+'/'+document.id,{responseType:'blob'}).pipe(timeout(45_000)));
      downloadDocument(await requirePdf(response),document.signature+'.pdf');
    }catch(error){this.documentMessage=await documentErrorMessage(error,'Nie udało się pobrać dokumentu.');}
  }

  async preview(document:DocumentItem){
    this.closePreview();
    const generation=this.previewGeneration;
    this.previewDocument=document;
    this.previewBusy=true;
    try{
      const response=await firstValueFrom(this.http.get(this.reportUrl+'/'+document.id+'/preview',{responseType:'blob'}).pipe(timeout(45_000)));
      const pdf=await requirePdf(response);
      if(generation!==this.previewGeneration)return;
      this.previewObjectUrl=URL.createObjectURL(pdf);
      this.previewUrl=this.sanitizer.bypassSecurityTrustUrl(this.previewObjectUrl);
    }catch(error){
      const message=await documentErrorMessage(error,'Nie udało się otworzyć podglądu PDF.');
      if(generation===this.previewGeneration)this.previewError=message;
    }finally{
      if(generation===this.previewGeneration)this.previewBusy=false;
    }
  }

  closePreview(){
    this.previewGeneration++;
    this.previewDocument=null;
    this.previewUrl=null;
    this.previewBusy=false;
    this.previewError='';
    this.revokePreviewUrl();
  }
  private revokePreviewUrl(){if(this.previewObjectUrl){URL.revokeObjectURL(this.previewObjectUrl);this.previewObjectUrl='';}}
  async remove(doc:DocumentItem){
    if(!this.isAdmin||this.removingDocumentId!==null
      ||!confirm(`Usunąć dokument ${doc.signature} „${doc.title}” z archiwum? Tej operacji nie można cofnąć.`))return;
    this.removingDocumentId=doc.id;
    this.documentMessage='';
    try{
      await firstValueFrom(this.http.delete(this.adminUrl+'/documents/'+doc.id).pipe(timeout(20_000)));
      this.documents=this.documents.filter(item=>item.id!==doc.id);
      if(this.previewDocument?.id===doc.id)this.closePreview();
      this.documentMessage=`Usunięto ${doc.signature}.`;
    }catch(error){
      this.documentMessage=await documentErrorMessage(error,'Nie udało się usunąć dokumentu.');
      if(this.activeDocumentMissing(error))this.documents=this.documents.filter(item=>item.id!==doc.id);
    }finally{
      this.removingDocumentId=null;
    }
  }

  private activeDocumentMissing(error:unknown){
    return typeof error==='object'&&error!==null&&'status' in error&&error.status===404;
  }
}
