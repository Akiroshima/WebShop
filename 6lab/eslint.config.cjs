// ESLint: TypeScript-код клиента (angular-eslint + typescript-eslint) и Angular-шаблоны.
// Проверка в CI — джоба lint-client, воркфлоу pr-checks.yml.
// Стиль (кавычки, точки с запятой, отступы) — Prettier; ESLint отвечает за корректность.
const eslint = require('@eslint/js');
const tseslint = require('typescript-eslint');
const angular = require('angular-eslint');
const prettier = require('eslint-config-prettier');

module.exports = tseslint.config(
  {
    files: ['**/*.ts'],
    ignores: ['node_modules/**', 'dist/**', '.angular/**', 'out-tsc/**'],
    extends: [eslint.configs.recommended, ...tseslint.configs.recommended, ...angular.configs.tsRecommended],
    processor: angular.processInlineTemplates,
    rules: {
      '@angular-eslint/directive-selector': ['error', { type: 'attribute', prefix: 'app', style: 'camelCase' }],
      '@angular-eslint/component-selector': ['error', { type: 'element', prefix: 'app', style: 'kebab-case' }],
      '@typescript-eslint/no-unused-vars': [
        'error',
        { argsIgnorePattern: '^_', varsIgnorePattern: '^_', caughtErrorsIgnorePattern: '^_' },
      ],
      // В проекте встречается (err as any) для разбора HttpErrorResponse — допустимо.
      '@typescript-eslint/no-explicit-any': 'off',
    },
  },
  {
    files: ['**/*.html'],
    extends: [...angular.configs.templateRecommended, ...angular.configs.templateAccessibility],
    rules: {
      // Поля ввода — компоненты PrimeNG внутри <label>; анализатор знает только нативные
      // контролы, поэтому перечисляем их явно (правило остаётся включённым).
      '@angular-eslint/template/label-has-associated-control': [
        'error',
        {
          controlComponents: ['p-inputmask', 'p-inputnumber', 'p-select', 'p-checkbox'],
        },
      ],
    },
  },
  // Отключает правила ESLint о стиле, которые спорят с Prettier (форматирование — его работа).
  prettier,
);
