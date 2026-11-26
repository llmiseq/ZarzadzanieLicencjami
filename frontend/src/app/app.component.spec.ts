import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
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

  it('refreshes the dashboard table list when an existing session becomes visible', () => {
    const component = TestBed.createComponent(AppComponent).componentInstance;
    const http = TestBed.inject(HttpTestingController);
    const existingTable = { id: 'l100', name: 'L100', description: '', columns: [] };
    const addedTable = { id: 'hades', name: 'Hades', description: '', columns: [] };
    component.loggedIn = true;
    component.role = 'User';
    component.workspaceMode = 'dashboard';
    component.tables = [existingTable];
    component.selected = existingTable;
    spyOnProperty(document, 'visibilityState', 'get').and.returnValue('visible');

    component.onSessionVisibilityChange();
    const now = Date.now();
    http.expectOne('/api/auth/session').flush({
      serverNow: new Date(now).toISOString(),
      idleExpiresAt: new Date(now + 60_000).toISOString(),
      expiresAt: new Date(now + 120_000).toISOString()
    });
    http.expectOne('/api/tables').flush([addedTable, existingTable]);

    expect(component.tables.map(table => table.name)).toEqual(['Hades', 'L100']);
    expect(component.selected).toEqual(existingTable);
    http.verify();
  });

  it('submits a missing group table only after confirming the account changes', () => {
    const component = TestBed.createComponent(AppComponent).componentInstance;
    const http = TestBed.inject(HttpTestingController);
    const employee = {
      id: 'employee', firstName: 'Anna', lastName: 'Testowa', department: 'Testy', position: 'Specjalistka',
      description: 'Konto testowe', extraFields: '{}', workgroupId: 'group', grants: [{ managedTableId: 'l100' }]
    };
    component.tables = [
      { id: 'hades', name: 'Hades', description: '', columns: [] },
      { id: 'l100', name: 'L100', description: '', columns: [] }
    ];
    component.employeeWorkgroups = [{
      id: 'group', name: 'HADES', description: '', hiddenModules: [], supportEnabled: true, memberCount: 1,
      accessTemplate: { tableIds: ['hades', 'l100'], permissions: [] }
    }];
    component.editEmployee(employee);
    expect(component.employeeMissingGroupTableNames).toBe('Hades');

    component.reviewMissingGroupTables();
    component.saveEmployee();
    http.expectNone('/api/admin/employees/employee');
    component.employeeConfirmationInput = component.employeeConfirmationCode;
    component.saveEmployee();

    const save = http.expectOne('/api/admin/employees/employee');
    expect(save.request.method).toBe('PUT');
    expect(save.request.body.tableIds).toEqual(['l100', 'hades']);
    http.verify();
  });
});
