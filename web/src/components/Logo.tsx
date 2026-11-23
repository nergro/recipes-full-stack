// A simple cooking pot. Uses currentColor, so it follows the text colour.
export default function Logo() {
  return (
    <svg className="logo" viewBox="0 0 24 24" width="26" height="26" aria-hidden="true">
      <path
        d="M4 10h16v6a4 4 0 0 1-4 4H8a4 4 0 0 1-4-4v-6Z M2 10h20 M9 6c0-1 1-1.5 1-2.5 M14 6c0-1 1-1.5 1-2.5"
        fill="none"
        stroke="currentColor"
        strokeWidth="1.8"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  )
}
