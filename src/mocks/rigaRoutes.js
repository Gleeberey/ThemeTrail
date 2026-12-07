// Snapshot of the real catalogue for Riga (GET /api/routes?cityId=8 on the
// local stack, first two stops of each route). Used by the mock API so the
// city switch can be tested without a backend. Texts, coordinates and
// image licences come from the imported Wikidata / Wikimedia Commons data.
export const rigaRoutes = [
  {
    themeSlug: 'history',
    title: 'Исторический центр Риги: от Рижского замка до Монумента Свободы',
    subtitle: 'Ганзейский город на Даугаве',
    description:
      'Маршрут объединяет главные исторические места Старой Риги: замок, собор, средневековые дома, оборонительную башню и памятник независимости.',
    icon: 'history',
    imageUrl:
      'https://thumb.wikimedia.org/wikipedia/commons/thumb/2/2b/Riga_Pils_Latvia_%28cropped%29.jpg/960px-Riga_Pils_Latvia_%28cropped%29.jpg',
    imageAttribution: {
      author: 'Jorge Franganillo',
      license: 'CC BY 2.0',
      licenseUrl: 'https://creativecommons.org/licenses/by/2.0',
      sourceUrl:
        'https://commons.wikimedia.org/wiki/File:Riga_Pils_Latvia_(cropped).jpg',
    },
    places: [
      {
        name: 'Рижский замок',
        description:
          'Замок на берегу Даугавы, основанный в XIV веке; сегодня в нём резиденция президента и музеи.',
        address: 'Pils laukums 3, Rīga',
        imageUrl:
          'https://thumb.wikimedia.org/wikipedia/commons/thumb/2/2b/Riga_Pils_Latvia_%28cropped%29.jpg/960px-Riga_Pils_Latvia_%28cropped%29.jpg',
        imageAlt: 'Рижский замок',
        latitude: 56.95095,
        longitude: 24.100636,
        sourceUrl:
          'https://ru.wikipedia.org/wiki/%D0%A0%D0%B8%D0%B6%D1%81%D0%BA%D0%B8%D0%B9_%D0%B7%D0%B0%D0%BC%D0%BE%D0%BA',
        wikidataId: 'Q322183',
        imageAttribution: {
          author: 'Jorge Franganillo',
          license: 'CC BY 2.0',
          licenseUrl: 'https://creativecommons.org/licenses/by/2.0',
          sourceUrl:
            'https://commons.wikimedia.org/wiki/File:Riga_Pils_Latvia_(cropped).jpg',
        },
        visitOrder: 1,
      },
      {
        name: 'Три брата',
        description:
          'Три средневековых дома на улице Маза Пилс, самый старый жилой ансамбль города.',
        address: 'Mazā Pils iela 17, Rīga',
        imageUrl:
          'https://thumb.wikimedia.org/wikipedia/commons/thumb/5/5d/3_Brueder.jpg/960px-3_Brueder.jpg',
        imageAlt: 'Три брата',
        latitude: 56.950332,
        longitude: 24.104281,
        sourceUrl:
          'https://ru.wikipedia.org/wiki/%D0%A2%D1%80%D0%B8_%D0%B1%D1%80%D0%B0%D1%82%D0%B0_%28%D0%A0%D0%B8%D0%B3%D0%B0%29',
        wikidataId: 'Q282196',
        imageAttribution: {
          author: 'Martin Thirolf',
          license: 'CC BY-SA 2.0 de',
          licenseUrl:
            'https://creativecommons.org/licenses/by-sa/2.0/de/deed.en',
          sourceUrl: 'https://commons.wikimedia.org/wiki/File:3_Brueder.jpg',
        },
        visitOrder: 2,
      },
    ],
  },
  {
    themeSlug: 'architecture',
    title: 'Архитектура Риги: от модерна до сталинских высоток',
    subtitle: 'Югендстиль и советские ансамбли',
    description:
      'В Риге один из лучших в Европе ансамблей модерна. Маршрут сочетает его с оперным театром, православным собором, зданием Академии наук и Центральным рынком.',
    icon: 'building',
    imageUrl:
      'https://thumb.wikimedia.org/wikipedia/commons/thumb/b/b7/La_rue_Alberta_%28Riga%29_%287581842090%29.jpg/960px-La_rue_Alberta_%28Riga%29_%287581842090%29.jpg',
    imageAttribution: {
      author: 'Jean-Pierre Dalbéra from Paris, France',
      license: 'CC BY 2.0',
      licenseUrl: 'https://creativecommons.org/licenses/by/2.0',
      sourceUrl:
        'https://commons.wikimedia.org/wiki/File:La_rue_Alberta_(Riga)_(7581842090).jpg',
    },
    places: [
      {
        name: 'Улица Алберта',
        description:
          'Улица, застроенная зданиями в стиле модерн начала XX века; декор фасадов — главное её достоинство.',
        address: 'Alberta iela, Rīga',
        imageUrl:
          'https://thumb.wikimedia.org/wikipedia/commons/thumb/b/b7/La_rue_Alberta_%28Riga%29_%287581842090%29.jpg/960px-La_rue_Alberta_%28Riga%29_%287581842090%29.jpg',
        imageAlt: 'Улица Алберта',
        latitude: 56.95904,
        longitude: 24.109712,
        sourceUrl:
          'https://ru.wikipedia.org/wiki/%D0%A3%D0%BB%D0%B8%D1%86%D0%B0_%D0%90%D0%BB%D1%8C%D0%B1%D0%B5%D1%80%D1%82%D0%B0_%28%D0%A0%D0%B8%D0%B3%D0%B0%29',
        wikidataId: 'Q2687278',
        imageAttribution: {
          author: 'Jean-Pierre Dalbéra from Paris, France',
          license: 'CC BY 2.0',
          licenseUrl: 'https://creativecommons.org/licenses/by/2.0',
          sourceUrl:
            'https://commons.wikimedia.org/wiki/File:La_rue_Alberta_(Riga)_(7581842090).jpg',
        },
        visitOrder: 1,
      },
      {
        name: 'Латвийская национальная опера',
        description: 'Оперный театр на бульваре, одна из главных сцен Латвии.',
        address: 'Aspazijas bulvāris 3, Rīga, LV-1050',
        imageUrl:
          'https://thumb.wikimedia.org/wikipedia/commons/thumb/e/ed/Opera_Nacional%2C_Riga%2C_Letonia%2C_2012-08-07%2C_DD_04.JPG/960px-Opera_Nacional%2C_Riga%2C_Letonia%2C_2012-08-07%2C_DD_04.JPG',
        imageAlt: 'Латвийская национальная опера',
        latitude: 56.949273,
        longitude: 24.114156,
        sourceUrl:
          'https://ru.wikipedia.org/wiki/%D0%9B%D0%B0%D1%82%D0%B2%D0%B8%D0%B9%D1%81%D0%BA%D0%B0%D1%8F_%D0%BD%D0%B0%D1%86%D0%B8%D0%BE%D0%BD%D0%B0%D0%BB%D1%8C%D0%BD%D0%B0%D1%8F_%D0%BE%D0%BF%D0%B5%D1%80%D0%B0',
        wikidataId: 'Q555773',
        imageAttribution: {
          author: 'Diego Delso',
          license: 'CC BY-SA 3.0',
          licenseUrl: 'https://creativecommons.org/licenses/by-sa/3.0',
          sourceUrl:
            'https://commons.wikimedia.org/wiki/File:Opera_Nacional,_Riga,_Letonia,_2012-08-07,_DD_04.JPG',
        },
        visitOrder: 2,
      },
    ],
  },
  {
    themeSlug: 'heritage',
    title: 'Память и еврейское наследие Риги',
    subtitle: 'Синагоги и музей оккупации',
    description:
      'Небольшой маршрут по местам памяти Риги: музей истории XX века, действующая синагога и место разрушенной в 1941 году синагоги.',
    icon: 'heritage',
    imageUrl:
      'https://thumb.wikimedia.org/wikipedia/commons/thumb/5/5c/Museum_of_the_Occupation_of_Latvia_%2809.09.2022%29.jpg/960px-Museum_of_the_Occupation_of_Latvia_%2809.09.2022%29.jpg',
    imageAttribution: {
      author: 'Nenea hartia',
      license: 'CC BY-SA 4.0',
      licenseUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
      sourceUrl:
        'https://commons.wikimedia.org/wiki/File:Museum_of_the_Occupation_of_Latvia_(09.09.2022).jpg',
    },
    places: [
      {
        name: 'Музей оккупации Латвии',
        description:
          'Музей, рассказывающий о периоде оккупации Латвии в XX веке.',
        address: 'Latviešu strēlnieku laukums 1',
        imageUrl:
          'https://thumb.wikimedia.org/wikipedia/commons/thumb/5/5c/Museum_of_the_Occupation_of_Latvia_%2809.09.2022%29.jpg/960px-Museum_of_the_Occupation_of_Latvia_%2809.09.2022%29.jpg',
        imageAlt: 'Музей оккупации Латвии',
        latitude: 56.946944,
        longitude: 24.106389,
        sourceUrl:
          'https://ru.wikipedia.org/wiki/%D0%9C%D1%83%D0%B7%D0%B5%D0%B9_%D0%BE%D0%BA%D0%BA%D1%83%D0%BF%D0%B0%D1%86%D0%B8%D0%B8_%D0%9B%D0%B0%D1%82%D0%B2%D0%B8%D0%B8',
        wikidataId: 'Q1586390',
        imageAttribution: {
          author: 'Nenea hartia',
          license: 'CC BY-SA 4.0',
          licenseUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
          sourceUrl:
            'https://commons.wikimedia.org/wiki/File:Museum_of_the_Occupation_of_Latvia_(09.09.2022).jpg',
        },
        visitOrder: 1,
      },
      {
        name: 'Пейтау-шул',
        description:
          'Единственная сохранившаяся в Риге довоенная синагога, действующая и сегодня.',
        address: 'Peitavas iela 6/8, Rīga',
        imageUrl:
          'https://thumb.wikimedia.org/wikipedia/commons/thumb/d/db/5-Riga_Syna-DSC04895.JPG/960px-5-Riga_Syna-DSC04895.JPG',
        imageAlt: 'Пейтау-шул',
        latitude: 56.945833,
        longitude: 24.110556,
        sourceUrl:
          'https://ru.wikipedia.org/wiki/%D0%9F%D0%B5%D0%B9%D1%82%D0%B0%D1%83-%D1%88%D1%83%D0%BB',
        wikidataId: 'Q1846214',
        imageAttribution: {
          author: 'FLLL',
          license: 'CC BY-SA 3.0',
          licenseUrl: 'https://creativecommons.org/licenses/by-sa/3.0',
          sourceUrl:
            'https://commons.wikimedia.org/wiki/File:5-Riga_Syna-DSC04895.JPG',
        },
        visitOrder: 2,
      },
    ],
  },
]
