export function ProtectShieldIllustration({ size = 84 }: { size?: number }) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 96 96"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      aria-hidden="true"
    >
      <rect x="8" y="8" width="80" height="80" rx="24" fill="#F5F3FF" />
      <path
        d="M48 20L70 29V45C70 60.5 60.6 73.1 48 77C35.4 73.1 26 60.5 26 45V29L48 20Z"
        fill="#6D28D9"
      />
      <path
        d="M48 26L64 32.5V45C64 56.9 57.1 66.8 48 70.3C38.9 66.8 32 56.9 32 45V32.5L48 26Z"
        fill="#4C1D95"
      />
      <path
        d="M41.5 48.5L46 53L56 42.5"
        stroke="#FFFFFF"
        strokeWidth="4.2"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  );
}
