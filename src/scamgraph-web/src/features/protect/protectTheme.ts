import { createTheme } from '@mui/material/styles';

export const protectColors = {
  primary: '#6D28D9',
  primaryDark: '#4C1D95',
  primaryLight: '#F5F3FF',
  background: '#F8F9FC',
  surface: '#FFFFFF',
  textPrimary: '#0F172A',
  textSecondary: '#64748B',
  border: '#E5E7EB',
  danger: '#DC2626',
  dangerBg: '#FEF2F2',
  dangerBorder: '#FECACA',
  warning: '#D97706',
  warningBg: '#FFFBEB',
  warningBorder: '#FDE68A',
  info: '#2563EB',
  infoBg: '#EFF6FF',
  infoBorder: '#BFDBFE',
};

export const protectTheme = createTheme({
  palette: {
    mode: 'light',
    primary: {
      main: protectColors.primary,
      dark: protectColors.primaryDark,
      light: protectColors.primaryLight,
      contrastText: '#FFFFFF',
    },
    error: {
      main: protectColors.danger,
      light: protectColors.dangerBg,
    },
    warning: {
      main: protectColors.warning,
      light: protectColors.warningBg,
    },
    info: {
      main: protectColors.info,
      light: protectColors.infoBg,
    },
    background: {
      default: protectColors.background,
      paper: protectColors.surface,
    },
    text: {
      primary: protectColors.textPrimary,
      secondary: protectColors.textSecondary,
    },
    divider: protectColors.border,
  },
  shape: {
    borderRadius: 16,
  },
  typography: {
    fontFamily: '"Be Vietnam Pro", system-ui, -apple-system, sans-serif',
    h1: {
      fontSize: 'clamp(1.5rem, 2.8vw, 2.125rem)',
      fontWeight: 800,
      lineHeight: 1.25,
      letterSpacing: '-0.025em',
    },
    h2: {
      fontSize: 'clamp(1.25rem, 2.2vw, 1.5rem)',
      fontWeight: 800,
      lineHeight: 1.3,
      letterSpacing: '-0.02em',
    },
    h3: {
      fontSize: '1.125rem',
      fontWeight: 700,
      lineHeight: 1.4,
    },
    subtitle1: {
      fontSize: '1rem',
      fontWeight: 600,
      lineHeight: 1.5,
    },
    body1: {
      fontSize: '1rem',
      lineHeight: 1.65,
    },
    body2: {
      fontSize: '0.9375rem',
      lineHeight: 1.6,
    },
    caption: {
      fontSize: '0.8125rem',
      lineHeight: 1.5,
    },
    button: {
      textTransform: 'none',
      fontWeight: 700,
      fontSize: '0.95rem',
    },
  },
  components: {
    MuiCssBaseline: {
      styleOverrides: {
        body: {
          backgroundColor: protectColors.background,
          color: protectColors.textPrimary,
        },
        'a:focus-visible, button:focus-visible, input:focus-visible, textarea:focus-visible, [tabindex]:focus-visible':
          {
            outline: `2px solid ${protectColors.primary}`,
            outlineOffset: 2,
          },
      },
    },
    MuiButton: {
      defaultProps: {
        disableElevation: true,
      },
      styleOverrides: {
        root: {
          minHeight: 44,
          borderRadius: 12,
          paddingInline: 18,
          transition: 'background-color 160ms ease, border-color 160ms ease, transform 120ms ease',
        },
      },
    },
    MuiPaper: {
      defaultProps: {
        elevation: 0,
      },
      styleOverrides: {
        root: {
          borderRadius: 20,
          border: `1px solid ${protectColors.border}`,
          boxShadow: '0 4px 20px rgba(15, 23, 42, 0.04)',
        },
      },
    },
    MuiOutlinedInput: {
      styleOverrides: {
        root: {
          borderRadius: 14,
          backgroundColor: '#FFFFFF',
        },
      },
    },
    MuiChip: {
      styleOverrides: {
        root: {
          borderRadius: 10,
          fontWeight: 600,
        },
      },
    },
  },
});
