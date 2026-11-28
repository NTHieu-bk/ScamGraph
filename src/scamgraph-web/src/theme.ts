import { createTheme } from '@mui/material/styles';

export const operateTheme = createTheme({
  palette: {
    mode: 'light',
    primary: {
      main: '#1D4ED8',
      dark: '#1E3A8A',
      light: '#EFF6FF',
      contrastText: '#FFFFFF',
    },
    secondary: {
      main: '#0F172A',
      contrastText: '#FFFFFF',
    },
    error: {
      main: '#B91C1C',
      light: '#FEF2F2',
    },
    warning: {
      main: '#B45309',
      light: '#FFFBEB',
    },
    success: {
      main: '#15803D',
      light: '#F0FDF4',
    },
    background: {
      default: '#F8FAFC',
      paper: '#FFFFFF',
    },
    text: {
      primary: '#0F172A',
      secondary: '#334155',
    },
    divider: '#CBD5E1',
  },
  shape: {
    borderRadius: 8,
  },
  typography: {
    fontFamily: '"Be Vietnam Pro", system-ui, -apple-system, sans-serif',
    h1: { fontSize: '1.5rem', fontWeight: 700, lineHeight: 1.3, letterSpacing: '-0.02em' },
    h2: { fontSize: '1.25rem', fontWeight: 700, lineHeight: 1.35, letterSpacing: '-0.015em' },
    h3: { fontSize: '1.0625rem', fontWeight: 600, lineHeight: 1.4 },
    subtitle1: { fontSize: '0.9375rem', fontWeight: 600, lineHeight: 1.45 },
    body1: { fontSize: '0.9375rem', lineHeight: 1.6 },
    body2: { fontSize: '0.84375rem', lineHeight: 1.55 },
    button: { textTransform: 'none', fontWeight: 600, fontSize: '0.875rem' },
  },
  components: {
    MuiButton: {
      defaultProps: {
        disableElevation: true,
      },
      styleOverrides: {
        root: {
          minHeight: 38,
          paddingInline: 14,
          borderRadius: 6,
          transition: 'background-color 160ms cubic-bezier(0.16, 1, 0.3, 1), border-color 160ms ease',
        },
      },
    },
    MuiPaper: {
      defaultProps: {
        elevation: 0,
      },
      styleOverrides: {
        root: {
          border: '1px solid #CBD5E1',
          boxShadow: '0 1px 2px rgba(15, 23, 42, 0.04)',
        },
      },
    },
    MuiChip: {
      styleOverrides: {
        root: {
          fontWeight: 600,
          borderRadius: 6,
        },
      },
    },
  },
});
