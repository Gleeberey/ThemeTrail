function Icon({ name, className = '' }) {
  const icons = {
    pin: (
      <>
        <path d="M20 10c0 6-8 11-8 11S4 16 4 10a8 8 0 1 1 16 0Z" />
        <circle cx="12" cy="10" r="2.5" />
      </>
    ),

    walk: (
      <>
        <circle cx="14" cy="4" r="2" />
        <path d="m7 21 4-7 4 3 1 4M8 12l2-5 4 1 3 4h3M10 7l1 7" />
      </>
    ),

    bike: (
      <>
        <circle cx="6" cy="16" r="3.5" />
        <circle cx="18" cy="16" r="3.5" />
        <path d="M6 16l4-7h5l3 7M10 9 8.5 6H6.5M12 16l3-7M14 6h2" />
      </>
    ),

    car: (
      <>
        <path d="M5 16V12l2-5h10l2 5v4H5Z" />
        <path d="M5 12h14M5 16v2M19 16v2" />
        <circle cx="8.5" cy="14" r=".5" />
        <circle cx="15.5" cy="14" r=".5" />
      </>
    ),

    arrow: <path d="M4 12h16m-6-6 6 6-6 6" />,

    check: <path d="m5 12 4 4L19 6" />,

    history: (
      <>
        <path d="m3 9 9-6 9 6H3Zm2 11h14M6 9v8m6-8v8m6-8v8M3 21h18" />
      </>
    ),

    building: (
      <>
        <path d="M4 21V7h8v14m0-17h8v17M2 21h20M7 11h2m-2 4h2m6-7h2m-2 4h2m-2 4h2" />
      </>
    ),

    heritage: (
      <>
        <path d="m12 3 8 14H4L12 3Zm0 18L4 7h16l-8 14Z" />
      </>
    ),

    heart: (
      <path d="M12 20.5s-8-4.9-8-11A4.6 4.6 0 0 1 12 6.6a4.6 4.6 0 0 1 8 2.9c0 6.1-8 11-8 11Z" />
    ),

    'heart-filled': (
      <path
        fill="currentColor"
        d="M12 20.5s-8-4.9-8-11A4.6 4.6 0 0 1 12 6.6a4.6 4.6 0 0 1 8 2.9c0 6.1-8 11-8 11Z"
      />
    ),

    route: (
      <>
        <circle cx="6" cy="19" r="2" />
        <circle cx="18" cy="5" r="2" />
        <path d="M8 19h7.5a3.5 3.5 0 0 0 0-7h-7a3.5 3.5 0 0 1 0-7H16" />
      </>
    ),

    // Weather kinds returned by GET /api/weather.
    clear: (
      <>
        <circle cx="12" cy="12" r="4" />
        <path d="M12 2v2m0 16v2M4.9 4.9l1.4 1.4m11.4 11.4 1.4 1.4M2 12h2m16 0h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4" />
      </>
    ),

    'partly-cloudy': (
      <>
        <path d="M8 3v1.5M3.8 4.8l1 1M2 9h1.5m8.7-4.2-1 1" />
        <path d="M5.4 11.6A4 4 0 1 1 12 7.5" />
        <path d="M8 20h9a4 4 0 0 0 .5-8 5.5 5.5 0 0 0-10.4 1.5A3.3 3.3 0 0 0 8 20Z" />
      </>
    ),

    'clear-night': <path d="M20 14.5A8 8 0 0 1 9.5 4a8 8 0 1 0 10.5 10.5Z" />,

    'partly-cloudy-night': (
      <>
        <path d="M13.5 4.5a4.5 4.5 0 0 0 5.8 5.8A4.5 4.5 0 1 1 13.5 4.5Z" />
        <path d="M6 20h9a4 4 0 0 0 .5-8 5.5 5.5 0 0 0-10.4 1.5A3.3 3.3 0 0 0 6 20Z" />
      </>
    ),

    cloudy: (
      <path d="M7 19h10a4.5 4.5 0 0 0 .6-9A6 6 0 0 0 6.2 11.6 3.8 3.8 0 0 0 7 19Z" />
    ),

    fog: <path d="M4 10h16M3 14h18M5 18h14M7 6h10" />,

    drizzle: (
      <>
        <path d="M7 15h10a4.5 4.5 0 0 0 .6-9A6 6 0 0 0 6.2 7.6 3.8 3.8 0 0 0 7 15Z" />
        <path d="M9 18v1m4-1v1m4-1v1" />
      </>
    ),

    rain: (
      <>
        <path d="M7 14h10a4.5 4.5 0 0 0 .6-9A6 6 0 0 0 6.2 6.6 3.8 3.8 0 0 0 7 14Z" />
        <path d="m9 17-1 3m5-3-1 3m5-3-1 3" />
      </>
    ),

    snow: (
      <>
        <path d="M7 14h10a4.5 4.5 0 0 0 .6-9A6 6 0 0 0 6.2 6.6 3.8 3.8 0 0 0 7 14Z" />
        <path d="M8 18h.01M12 18h.01M16 18h.01M10 21h.01M14 21h.01" />
      </>
    ),

    thunderstorm: (
      <>
        <path d="M7 14h10a4.5 4.5 0 0 0 .6-9A6 6 0 0 0 6.2 6.6 3.8 3.8 0 0 0 7 14Z" />
        <path d="m12 14-2 4h4l-2 4" />
      </>
    ),

    unknown: (
      <>
        <circle cx="12" cy="12" r="9" />
        <path d="M9.5 9.5a2.5 2.5 0 1 1 3.5 2.3c-.6.3-1 .8-1 1.5V14m0 3h.01" />
      </>
    ),
  }

  return (
    <svg
      className={className}
      data-icon={name}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.5"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
    >
      {icons[name]}
    </svg>
  )
}

export default Icon
