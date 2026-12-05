import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';

import { Confirmation, ConfirmationService, MessageService } from 'primeng/api';

import { Address } from '../../../shared/models';
import { AddressesPage } from './addresses';

/**
 * Интеграционная зона B-18 · Экран «Адреса доставки»: реальный шаблон компонента, запросы
 * /api/v1/me/addresses и разбор ответа сервера.
 * HTTP-контракт адресов со стороны API проверяет серверная зона B-16.
 */
describe('B-18 · Адреса доставки', () => {
  let fixture: ComponentFixture<AddressesPage>;
  let page!: AddressesPage;
  let http: HttpTestingController;
  let confirmations!: ConfirmationService;

  const home: Address = {
    id: 'a-home',
    userId: 'u1',
    label: 'Дом',
    recipient: 'Анна Смирнова',
    phone: '+79991234567',
    city: 'Москва',
    street: 'ул. Лесная',
    house: '7',
    apartment: '24',
    entrance: '2',
    floor: '5',
    intercom: '24',
    postalCode: '125047',
    isDefault: true,
  };

  const work: Address = {
    ...home,
    id: 'a-work',
    label: 'Работа',
    street: 'ул. Тверская',
    house: '12',
    isDefault: false,
  };

  const cards = () => fixture.debugElement.queryAll(By.css('article.addr-card'));
  const text = (index: number) => cards()[index].nativeElement.textContent as string;

  function fillDraft(house: string, isDefault = false): void {
    page.openCreate();
    page.update('recipient', 'Анна Смирнова');
    page.update('phone', '+79995551100');
    page.update('city', 'Москва');
    page.update('street', 'ул. Тестовая');
    page.update('house', house);
    page.update('isDefault', isDefault);
    fixture.detectChanges();
  }

  function flushList(addresses: Address[]): void {
    http.expectOne({ method: 'GET', url: '/api/v1/me/addresses' }).flush(addresses);
    fixture.detectChanges();
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AddressesPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideNoopAnimations(),
        MessageService,
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(AddressesPage);
    page = fixture.componentInstance;
    http = TestBed.inject(HttpTestingController);
    // ConfirmationService объявлен в самом компоненте — берём из его инжектора.
    confirmations = fixture.debugElement.injector.get(ConfirmationService);
    fixture.detectChanges();
    http.expectOne({ method: 'GET', url: '/api/v1/me/addresses' }).flush([home, work]);
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  it('показывает адреса пользователя и помечает основной', () => {
    expect(cards().length).toBe(2);
    expect(text(0)).toContain('ул. Лесная, д. 7');
    expect(text(0)).toContain('Основной');
    expect(text(1)).not.toContain('Основной');
  });

  it('новый адрес: POST с полями формы, пустые необязательные уходят как null', () => {
    fillDraft('101');

    page.save();
    fixture.detectChanges();

    const request = http.expectOne({ method: 'POST', url: '/api/v1/me/addresses' });
    expect(request.request.body).toEqual(
      jasmine.objectContaining({
        label: null,
        recipient: 'Анна Смирнова',
        phone: '+79995551100',
        city: 'Москва',
        street: 'ул. Тестовая',
        house: '101',
        apartment: null,
        postalCode: null,
        isDefault: false,
      }),
    );
    request.flush(
      { ...home, id: 'a-new', house: '101', isDefault: false },
      { status: 201, statusText: 'Created' },
    );
    flushList([home, work]);
  });

  it('адрес по умолчанию: PUT с isDefault=true', () => {
    page.makeDefault(work);

    const request = http.expectOne({ method: 'PUT', url: '/api/v1/me/addresses/a-work' });
    expect(request.request.body).toEqual(
      jasmine.objectContaining({ id: 'a-work', isDefault: true }),
    );
    request.flush({ ...work, isDefault: true });
    flushList([
      { ...home, isDefault: false },
      { ...work, isDefault: true },
    ]);
  });

  it('удаление: пока пользователь не подтвердил — запроса нет; после подтверждения — DELETE', () => {
    // Подтверждение перехватывается: DELETE уходит только после нажатия «Удалить» в диалоге.
    // accept в типе Confirmation объявлен как Function — приводим к вызываемому типу.
    let accept: () => void | undefined;
    const confirm = spyOn(confirmations, 'confirm').and.callFake((options: Confirmation) => {
      accept = options.accept as () => void;
      return confirmations;
    });

    page.askDelete(work);

    http.expectNone(() => true);
    expect(confirm).toHaveBeenCalledTimes(1);

    accept!();
    http
      .expectOne({ method: 'DELETE', url: '/api/v1/me/addresses/a-work' })
      .flush(null, { status: 204, statusText: 'No Content' });
    flushList([home]);

    expect(cards().length).toBe(1);
  });

  it('обязательные поля не заполнены — запрос не отправляется', () => {
    page.openCreate();
    page.update('recipient', 'Анна Смирнова');
    fixture.detectChanges();

    page.save();

    http.expectNone(() => true);
  });
});
