import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';

import { MessageService } from 'primeng/api';

import { SecurityPage } from './security';

/**
 * Интеграционная зона B-17 · Экран «Безопасность» (смена пароля): реальный шаблон компонента,
 * правила пароля, запрос PUT /api/v1/me/password и разбор ответа сервера.
 * HTTP-контракт смены пароля со стороны API проверяет серверная зона B-16.
 */
describe('B-17 · Смена пароля', () => {
  let fixture: ComponentFixture<SecurityPage>;
  let http: HttpTestingController;
  let notifications: jasmine.SpyObj<MessageService>;

  const input = (name: string) =>
    fixture.debugElement.query(By.css(`input[formControlName="${name}"]`))
      .nativeElement as HTMLInputElement;
  const submitButton = () =>
    fixture.debugElement.query(By.css('button[type="submit"]')).nativeElement as HTMLButtonElement;
  const banner = () =>
    fixture.debugElement.query(By.css('.security-card__banner'))
      ?.nativeElement as HTMLElement | null;
  const passedRules = () =>
    fixture.debugElement
      .queryAll(By.css('.security-rules li'))
      .filter((li) => li.nativeElement.classList.contains('is-passed')).length;

  function type(name: string, value: string): void {
    const element = input(name);
    element.value = value;
    element.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function fillForm(current: string, password: string, confirm: string): void {
    type('currentPassword', current);
    type('password', password);
    type('confirm', confirm);
  }

  function submit(): void {
    submitButton().click();
    fixture.detectChanges();
  }

  beforeEach(async () => {
    notifications = jasmine.createSpyObj<MessageService>('MessageService', ['add', 'clear']);
    await TestBed.configureTestingModule({
      imports: [SecurityPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: MessageService, useValue: notifications },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(SecurityPage);
    http = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  it('правила пароля отмечаются выполненными по мере ввода', () => {
    expect(passedRules()).withContext('пустой пароль: ни одно правило не выполнено').toBe(0);

    type('password', 'Kот2026!');

    expect(passedRules()).withContext('сложный пароль выполняет все 4 правила').toBe(4);
  });

  it('слабый новый пароль — запрос не отправляется', () => {
    fillForm('customer123', 'слабый', 'слабый');

    submit();

    http.expectNone(() => true);
    expect(notifications.add).not.toHaveBeenCalled();
  });

  it('новый пароль не совпадает с повтором — запрос не отправляется', () => {
    fillForm('customer123', 'НовыйПароль7!', 'ДругойПароль7!');
    input('confirm').dispatchEvent(new Event('blur'));

    submit();

    http.expectNone(() => true);
    expect(fixture.debugElement.query(By.css('.field__error')).nativeElement.textContent).toContain(
      'Пароли не совпадают',
    );
  });

  it('отправляет текущий и новый пароль на PUT /me/password и очищает форму', () => {
    fillForm('customer123', 'НовыйПароль7!', 'НовыйПароль7!');

    submit();

    const request = http.expectOne({ method: 'PUT', url: '/api/v1/me/password' });
    expect(request.request.body).toEqual({
      currentPassword: 'customer123',
      password: 'НовыйПароль7!',
    });
    request.flush(null);
    fixture.detectChanges();

    expect(notifications.add).toHaveBeenCalledWith(
      jasmine.objectContaining({
        severity: 'success',
        detail: 'Пароль изменён. В следующий раз входите с новым паролем',
      }),
    );
    expect(input('currentPassword').value).toBe('');
    expect(input('password').value).toBe('');
  });

  it('неверный текущий пароль — сообщение сервера в баннере, форма не очищается', () => {
    fillForm('wrong!', 'НовыйПароль7!', 'НовыйПароль7!');

    submit();

    http
      .expectOne({ method: 'PUT', url: '/api/v1/me/password' })
      .flush({ message: 'Неверный текущий пароль' }, { status: 400, statusText: 'Bad Request' });
    fixture.detectChanges();

    expect(banner()?.textContent).toContain('Неверный текущий пароль');
    expect(input('password').value).toBe('НовыйПароль7!');
  });
});
