const { test } = require('node:test');
const assert = require('node:assert/strict');
const { archiveDraftFor } = require('../.test-build/archive-actions.js');
const columns = ['id','code','old_code','current'].map((name,i) => ({
  name, id:String(i), dataType: i===3?'BOOLEAN':'TEXT', isPrimaryKey:i===0, isAutoIncrement:i===0, isNullable:false
}));
const row = {id:4, code:'ABC', old_code:'OLD', current:true};

test('existing defaults and new rules prepare independent drafts from the original', () => {
  const rules = [
    {columnName:'current',isEditable:true,isAutomated:true,defaultValue:false,newRecordAction:{mode:'set',value:true}},
    {columnName:'old_code',newRecordAction:{mode:'copy',sourceColumnId:'1'}}
  ];
  const old = archiveDraftFor('archived',columns,rules,row);
  assert.equal(old.current,false);
  old.code = 'edited';
  const next = archiveDraftFor('new',columns,rules,row,old);
  assert.deepEqual({...next},{code:'edited',old_code:'ABC',current:true});
  assert.equal(row.current,true);
  assert.equal('id' in old,false);
});

test('automation runs independently of manual edit visibility and a deleted copy source stops preparation', () => {
  assert.equal(archiveDraftFor('archived',columns,[{columnName:'current',isAutomated:true,isEditable:false,defaultValue:false}],row).current,false);
  assert.equal(archiveDraftFor('archived',columns,[{columnName:'code',isAutomated:false,isEditable:false,defaultValue:null}],row).code,'ABC');
  assert.throws(() => archiveDraftFor('new',columns,[{columnName:'code',newRecordAction:{mode:'copy',sourceColumnId:'missing'}}],row),/źródłowe/);
});
