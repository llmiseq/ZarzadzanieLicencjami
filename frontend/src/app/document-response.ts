import { HttpErrorResponse } from '@angular/common/http';
import { TimeoutError } from 'rxjs';

// Żądanie pliku może zwrócić błąd JSON jako Blob. Odczytujemy komunikat przed pokazaniem go w widoku.
export async function documentErrorMessage(error:unknown,fallback:string):Promise<string>{
  if(error instanceof TimeoutError)return 'Serwer nie odpowiedział na czas. Spróbuj ponownie.';
  if(!(error instanceof HttpErrorResponse))return error instanceof Error?error.message:fallback;
  let body:unknown=error.error;
  if(body instanceof Blob){
    try{body=JSON.parse(await body.text());}catch{body=null;}
  }
  const payload=body as {message?:unknown;requestId?:unknown}|null;
  const message=typeof payload?.message==='string'&&payload.message.trim()?payload.message
    :error.status===401?'Sesja wygasła. Zaloguj się ponownie.'
    :error.status===403?'Brak uprawnień do tej operacji.'
    :error.status===404?'Dokument nie znajduje się już w archiwum.'
    :fallback;
  return typeof payload?.requestId==='string'?`${message} (ID: ${payload.requestId})`:message;
}

export async function requirePdf(blob:Blob):Promise<Blob>{
  if(await blob.slice(0,5).text()!=='%PDF-')throw new Error('Serwer nie zwrócił poprawnego pliku PDF.');
  return blob.type==='application/pdf'?blob:new Blob([blob],{type:'application/pdf'});
}

export function downloadDocument(blob:Blob,name:string){
  const url=URL.createObjectURL(blob);
  const link=document.createElement('a');
  link.href=url;
  link.download=name;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(()=>URL.revokeObjectURL(url),60_000);
}
