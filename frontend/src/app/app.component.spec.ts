import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { AppComponent } from './app.component';

describe('AppComponent', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [AppComponent], providers: [provideHttpClient(), provideHttpClientTesting()] }).compileComponents();
  });
  it('maps data types to appropriate form inputs', () => {
    const component = TestBed.createComponent(AppComponent).componentInstance;
    expect(component.cellType('BOOLEAN')).toBe('checkbox');
    expect(component.cellType('DATE')).toBe('date');
    expect(component.cellType('BIGINT')).toBe('number');
    expect(component.cellType('TEXT')).toBe('textarea');
  });
  it('keeps pagination within one page when there are no rows', () => {
    const component = TestBed.createComponent(AppComponent).componentInstance;
    expect(component.pageCount).toBe(1);
  });
});
