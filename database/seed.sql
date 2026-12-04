-- ThemeTrail initial seed data
-- PostgreSQL 17

BEGIN;

-- 1. Cities

INSERT INTO cities (name, country_code)
VALUES ('Vilnius', 'LT');

-- 2. Themes

INSERT INTO themes (slug, name, description, icon)
VALUES
    (
        'history',
        'Исторический Вильнюс',
        'История и архитектура Старого города',
        'history'
    ),
    (
        'architecture',
        'Архитектура XX века',
        'Модернизм и архитектурное наследие XX века',
        'building'
    ),
    (
        'heritage',
        'Еврейское наследие',
        'История и культура еврейского Вильнюса',
        'heritage'
    );

-- 3. Routes

INSERT INTO routes (
    city_id,
    theme_id,
    slug,
    title,
    subtitle,
    description,
    image_url
)
SELECT
    c.id,
    t.id,
    v.slug,
    t.name,
    v.subtitle,
    v.description,
    'https://images.unsplash.com/' || v.photo
        || '?auto=format&fit=crop&w=700&q=85'
FROM (
    VALUES
        (
            'history',
            'Сквозь века и улочки Старого города',
            'От Кафедральной площади до готических шпилей — познакомьтесь с местами, с которых начиналась история города.',
            'photo-1667743350028-e0a17093d7e4'
        ),
        (
            'architecture',
            'Новый взгляд на знакомый город',
            'Откройте другую сторону Вильнюса: модернизм, смелые формы и здания, которые изменили облик города в XX веке.',
            'photo-1620480012482-71e8db98bfea'
        ),
        (
            'heritage',
            'Память, культура и истории людей',
            'Пройдите по следам еврейского Вильнюса — города учёных и мастеров, когда-то известного как Северный Иерусалим.',
            'photo-1578845832207-b74a206ac25d'
        )
) AS v(slug, subtitle, description, photo)
JOIN themes t ON t.slug = v.slug
CROSS JOIN cities c
WHERE c.name = 'Vilnius'
  AND c.country_code = 'LT';

-- 4. Places

INSERT INTO places (
    city_id,
    name,
    description,
    address,
    image_url,
    image_alt
)
SELECT
    c.id,
    v.name,
    v.description,
    v.address,
    'https://images.unsplash.com/' || v.photo
        || '?auto=format&fit=crop&w=700&q=85',
    v.alt
FROM (
    VALUES
        (
            'Кафедральный собор',
            'Сердце Вильнюса. Белоснежный собор у подножия Замковой горы хранит историю великих князей Литвы.',
            'Katedros aikštė 1',
            'photo-1667743350028-e0a17093d7e4',
            'Кафедральная площадь и колокольня Вильнюса'
        ),
        (
            'Башня Гедимина',
            'Символ города на Замковой горе. Отсюда открывается панорама красных крыш и реки Нерис.',
            'Arsenalo g. 5',
            'photo-1660562278746-72e961bb9644',
            'Панорама старого Вильнюса'
        ),
        (
            'Вильнюсский университет',
            'Один из старейших университетов Европы: уютные дворики, аркады и архитектура нескольких эпох.',
            'Universiteto g. 3',
            'photo-1578845832207-b74a206ac25d',
            'Историческая улица Вильнюса'
        ),
        (
            'Костёл Святой Анны',
            'Шедевр кирпичной готики с ажурным фасадом и изящными башнями.',
            'Maironio g. 8',
            'photo-1681675897611-055c244f7096',
            'Церковная архитектура Вильнюса'
        ),
        (
            'Дворец бракосочетаний',
            'Выразительное здание 1970-х годов — пример литовского модернизма.',
            'K. Kalinausko g. 21',
            'photo-1620480012482-71e8db98bfea',
            'Архитектурная среда Вильнюса'
        ),
        (
            'Театр оперы и балета',
            'Монументальные стеклянные фасады и просторные фойе отражают архитектуру XX века.',
            'A. Vienuolio g. 1',
            'photo-1660562278746-72e961bb9644',
            'Городская застройка Вильнюса'
        ),
        (
            'Национальная галерея',
            'Пространство для литовского искусства в здании с характерными геометрическими формами.',
            'Konstitucijos pr. 22',
            'photo-1667072464942-14b7c14622e8',
            'Вид на современный Вильнюс'
        ),
        (
            'Дворец концертов и спорта',
            'Здание с необычной изогнутой крышей на берегу Нерис.',
            'Rinktinės g. 1',
            'photo-1620480012482-71e8db98bfea',
            'Архитектура Вильнюса среди зелени'
        ),
        (
            'Хоральная синагога',
            'Открытая в 1903 году синагога — важное место духовной жизни еврейской общины.',
            'Pylimo g. 39',
            'photo-1578845832207-b74a206ac25d',
            'Улицы Старого города'
        ),
        (
            'Улица Жемайтийос',
            'Улица хранит память о культурной жизни еврейского Вильнюса.',
            'Žemaitijos g.',
            'photo-1578845832207-b74a206ac25d',
            'Историческая застройка Старого города'
        ),
        (
            'Место Большой синагоги',
            'Место бывшей синагоги напоминает об истории и духовном наследии еврейского квартала.',
            'Vokiečių g. 13A',
            'photo-1660562278746-72e961bb9644',
            'Старые кварталы Вильнюса'
        ),
        (
            'Памятник Виленскому Гаону',
            'Памятник выдающемуся мыслителю XVIII века в историческом квартале города.',
            'Žydų g. 3',
            'photo-1578845832207-b74a206ac25d',
            'Улица исторического центра'
        )
) AS v(name, description, address, photo, alt)
CROSS JOIN cities c
WHERE c.name = 'Vilnius'
  AND c.country_code = 'LT';

-- 5. Route places and visiting order

INSERT INTO route_places (
    route_id,
    place_id,
    visit_order
)
SELECT
    r.id,
    p.id,
    v.visit_order
FROM (
    VALUES
        ('history', 'Кафедральный собор', 'Katedros aikštė 1', 1),
        ('history', 'Башня Гедимина', 'Arsenalo g. 5', 2),
        ('history', 'Вильнюсский университет', 'Universiteto g. 3', 3),
        ('history', 'Костёл Святой Анны', 'Maironio g. 8', 4),

        ('architecture', 'Дворец бракосочетаний', 'K. Kalinausko g. 21', 1),
        ('architecture', 'Театр оперы и балета', 'A. Vienuolio g. 1', 2),
        ('architecture', 'Национальная галерея', 'Konstitucijos pr. 22', 3),
        ('architecture', 'Дворец концертов и спорта', 'Rinktinės g. 1', 4),

        ('heritage', 'Хоральная синагога', 'Pylimo g. 39', 1),
        ('heritage', 'Улица Жемайтийос', 'Žemaitijos g.', 2),
        ('heritage', 'Место Большой синагоги', 'Vokiečių g. 13A', 3),
        ('heritage', 'Памятник Виленскому Гаону', 'Žydų g. 3', 4)
) AS v(route_slug, place_name, place_address, visit_order)
JOIN routes r ON r.slug = v.route_slug
JOIN cities c ON c.id = r.city_id
JOIN places p ON p.name = v.place_name
    AND p.address = v.place_address
    AND p.city_id = r.city_id
WHERE c.name = 'Vilnius'
  AND c.country_code = 'LT';

COMMIT;