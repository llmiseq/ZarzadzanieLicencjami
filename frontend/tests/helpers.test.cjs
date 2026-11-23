const { test } = require('node:test');
const assert = require('node:assert/strict');
const { pageCount, inputTypeFor, queryParams, columnIdentifier } = require('../.test-build/helpers.js');

test('page count never drops below one and rounds up', () => {
  assert.equal(pageCount(0, 25), 1);
  assert.equal(pageCount(51, 25), 3);
});

test('form control matches supported column types', () => {
  assert.equal(inputTypeFor('BOOLEAN'), 'checkbox');
  assert.equal(inputTypeFor('DATE'), 'date');
  assert.equal(inputTypeFor('BIGINT'), 'number');
  assert.equal(inputTypeFor('DOUBLE PRECISION'), 'number');
  assert.equal(inputTypeFor('TEXT'), 'textarea');
});

test('column labels become safe database identifiers', () => {
  assert.equal(columnIdentifier('Nazwa licencji'), 'nazwa_licencji');
  assert.equal(columnIdentifier('Łączna cena'), 'laczna_cena');
  assert.equal(columnIdentifier('2026 wydanie'), 'pole_2026_wydanie');
});

test('query parameters preserve structured conditions and their logic', () => {
  const filters = [{ column: 'active', operator: 'eq', value: 'true' }, { column: 'seats', operator: 'gte', value: '20' }];
  const params = queryParams(2, 50, 'office', 'expires_at', true, filters, 'OR');
  assert.equal(params.get('page'), '2');
  assert.deepEqual(JSON.parse(params.get('filters')), filters);
  assert.equal(params.get('filterLogic'), 'OR');
  assert.equal(params.get('descending'), 'true');
});
