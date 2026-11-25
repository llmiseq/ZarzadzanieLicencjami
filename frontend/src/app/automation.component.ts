import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Column } from './models';
import { actionFor, ArchiveAction, ArchiveFieldRule, ArchiveStage, compatibleSource, inputValue } from './archive-actions';
import { inputTypeFor } from './helpers';

@Component({
  selector: 'zl-automation', standalone: true, imports: [CommonModule, FormsModule],
  templateUrl: './automation.component.html', styleUrls: ['./automation.component.css']
})
// Edytor reguł kopiowania i ustawiania wartości podczas archiwizacji.
export class AutomationComponent {
  @Input({required:true}) columns: Column[] = [];
  @Input({required:true}) rules: ArchiveFieldRule[] = [];
  @Output() changed = new EventEmitter<void>();
  readonly stages: ArchiveStage[] = ['archived','new'];
  readonly action = actionFor;
  readonly inputType = inputTypeFor;
  readonly parseInput = inputValue;
  picked: Record<ArchiveStage,string> = {archived:'', new:''};

  available(stage: ArchiveStage) {
    return this.rules.filter(rule => (stage === 'new' || rule.isEditable) && !actionFor(rule, stage));
  }
  active(stage: ArchiveStage) { return this.rules.filter(rule => actionFor(rule, stage)); }
  column(name: string) { return this.columns.find(col => col.name === name); }
  sources(col: Column) { return this.columns.filter(source => compatibleSource(source, col)); }
  add(stage: ArchiveStage) {
    const rule = this.available(stage).find(rule => rule.columnName === this.picked[stage]);
    if (!rule) return;
    this.write(rule, stage, {mode:'set', sourceColumnId:null, value:this.column(rule.columnName)?.dataType === 'BOOLEAN' ? false : null});
    this.picked[stage] = '';
  }
  changeMode(rule: ArchiveFieldRule, stage: ArchiveStage, mode: 'set'|'copy', column: Column) {
    this.write(rule, stage, { mode, sourceColumnId: mode === 'copy' ? this.sources(column)[0]?.id ?? null : null,
      value: mode === 'set' && column.dataType === 'BOOLEAN' ? false : null });
  }
  write(rule: ArchiveFieldRule, stage: ArchiveStage, action: ArchiveAction | null) {
    if (stage === 'archived') {
      rule.isAutomated = action !== null;
      rule.sourceColumnId = action?.sourceColumnId ?? null;
      rule.defaultValue = action?.value ?? null;
    } else {
      rule.newRecordAction = action;
    }
    this.changed.emit();
  }
  setValue(rule: ArchiveFieldRule, stage: ArchiveStage, value: unknown) {
    this.write(rule, stage, {mode:'set', sourceColumnId:null, value});
  }
  copyFrom(rule: ArchiveFieldRule, stage: ArchiveStage, sourceColumnId: string) {
    this.write(rule, stage, {mode:'copy', sourceColumnId, value:null});
  }
}
